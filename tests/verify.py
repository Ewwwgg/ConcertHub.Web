"""Run a published ConcertHub Release build with real isolated .NET User Secrets.
Requires Python 3.12+, Pillow and Playwright Chromium. Never prints any fixture secret.
"""
import html
import io
import json
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import tempfile
import time
from uuid import uuid4

from PIL import Image
from playwright.sync_api import sync_playwright

root = Path(__file__).resolve().parents[1]
project = root / "src/ConcertHub.Web/ConcertHub.Web.csproj"
output = root / "Screenshots"
output.mkdir(exist_ok=True)
dotnet = os.getenv("DOTNET_BIN") or shutil.which("dotnet") or "dotnet"
key = "PaymentSettings:ApiSecretToken"


def run(command, **kwargs):
    return subprocess.run(command, check=True, **kwargs)


def capture(page, name):
    image = page.screenshot(full_page=True, animations="disabled")
    with Image.open(io.BytesIO(image)) as pixels:
        pixels.save(output / (name + ".webp"), "WEBP", quality=85, method=6)


def make_env(home):
    env = os.environ.copy()
    for name in list(env):
        if re.match(r"(?i)(APPINSIGHTS|APPLICATIONINSIGHTS|PAYMENTSETTINGS|KEYVAULT)", name):
            del env[name]
    env.update({
        "HOME": str(home), "USERPROFILE": str(home), "APPDATA": str(home / "AppData"),
        "ASPNETCORE_ENVIRONMENT": "Development", "DOTNET_ENVIRONMENT": "Development",
        "Logging__Console__FormatterName": "json",
        "KeyVault__Enabled": "false", "ApplicationInsights__ConnectionString": "",
        "NO_PROXY": "127.0.0.1,localhost", "no_proxy": "127.0.0.1,localhost",
    })
    (home / "AppData").mkdir(exist_ok=True)
    return env


def port_number():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def verify(payments, app, temporary, status, token_value, expected, browser, sentinel):
    home = temporary / status
    home.mkdir()
    env = make_env(home)
    if token_value is not None:
        run([dotnet, "user-secrets", "--project", str(project), "set", key, token_value],
            env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    port = port_number()
    base = f"http://127.0.0.1:{port}"
    path = temporary / f"{status}.log"
    with path.open("w", encoding="utf-8") as log:
        process = subprocess.Popen([dotnet, str(app / "ConcertHub.Web.dll"), "--urls", base],
                                   env=env, cwd=app, stdout=log, stderr=subprocess.STDOUT)
        page = browser.new_page(viewport={"width": 1170, "height": 810})
        try:
            import urllib.request
            for _ in range(100):
                if process.poll() is not None:
                    raise RuntimeError("App exited during startup (see local runtime output)")
                try:
                    with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(base, timeout=0.5) as response:
                        assert response.status == 200
                        break
                except OSError:
                    time.sleep(.15)
            else:
                raise RuntimeError("App did not start")
            assert page.goto(base).ok
            assert page.get_by_test_id("concert-card").count() == 3
            if status == "configured":
                capture(page, "01-catalog")
                page.set_viewport_size({"width":390, "height":844})
                assert page.evaluate("document.documentElement.scrollWidth === innerWidth")
                capture(page, "05-catalog-mobile")
                page.set_viewport_size({"width":1170, "height":810})
            target = page.get_by_test_id("select-ticket").first.get_attribute("href")
            assert target.startswith("/tickets/")
            if status == "configured":
                assert page.request.post(base + target, form={"Quantity":2}).status == 400
                assert page.request.get(base + "/tickets/unknown").status == 404
            page.get_by_test_id("select-ticket").first.click()
            assert page.get_by_test_id("checkout-form").is_visible()
            anti = page.locator('[name=__RequestVerificationToken]').input_value()
            if status == "configured":
                bad = page.request.post(base + target,
                    form={"__RequestVerificationToken":anti, "Quantity":0})
                assert bad.status == 400 and "Оберіть від 1 до 5" in html.unescape(bad.text())
            quantity = page.locator("#Quantity")
            quantity.select_option("2") if quantity.evaluate("el => el.tagName") == "SELECT" else quantity.fill("2")
            if status == "configured":
                capture(page, "06-checkout")
            with page.expect_navigation() as navigation:
                page.get_by_test_id("pay").click()
            assert navigation.value.status == (200 if expected else 503)
            expected_marker = "approved" if expected else "declined"
            result = page.get_by_test_id("payment-result")
            assert result.get_attribute("data-status") == expected_marker, page.locator("main").inner_text()
            assert sentinel not in page.content()
            if expected:
                assert "DEMO-" in result.inner_text()
                assert re.search(r"1[\s\u202f\u00a0]?240", result.inner_text())
            if status in ("configured", "missing"):
                capture(page, "02-payment-approved" if expected else "03-payment-rejected")
        finally:
            page.close()
            process.terminate()
            try:
                process.wait(8)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait(8)

    raw = path.read_text(encoding="utf-8")
    # Check complete local process output, not just the selected lines in the screenshot.
    assert sentinel not in raw, "Test secret leaked into local logs"
    assert not token_value or not token_value.strip() or token_value not in raw, "Configured value leaked"
    rows = []
    for line in raw.splitlines():
        try:
            row = json.loads(line)
        except json.JSONDecodeError:
            continue
        if row.get("Category", "").endswith(".PaymentSimulator"):
            rows.append(row)
    assert len(rows) == 1, [x.get("EventId") for x in rows]
    row = rows[0]
    assert row["LogLevel"] == ("Information" if expected else "Error")
    assert row["EventId"] == (4100 if expected else 4101)
    assert set(row["State"]) <= {"Message", "ConcertId", "{OriginalFormat}"} and "ConcertId" in row["State"], list(row["State"])
    payments.append((status, row))
    print(f"PASS {status}: HTTP {200 if expected else 503}, {row['LogLevel']}, safe log")


def log_screenshot(browser, payments):
    cards = []
    for status, record in payments:
        label = {"configured":"Дійсний User Secret", "missing":"Секрет відсутній",
                 "whitespace":"Порожнє значення (пробіли)", "default":"Значення за замовчуванням"}[status]
        msg = html.escape(record["Message"])
        details = f"EventId={record['EventId']}  ·  ConcertId={html.escape(record['State']['ConcertId'])}"
        cards.append(f"<article><b>{html.escape(record['LogLevel'])}</b><span>{label}</span><code>{msg}<br>{details}</code></article>")
    doc = """<!doctype html><meta charset=utf-8><html lang=uk>
<style>html{background:#101019;color:#f3edf7;font:16px system-ui}
main{width:min(1020px,92vw);margin:40px auto} h1{margin:0;font-size:42px}
p,span{color:#bfb2cc}article{background:#1d1a2b;border:1px solid #423652;padding:16px 18px;
border-radius:9px;margin:12px 0}b{color:#e6aaff;margin-right:12px}
code{display:block;color:#ecf3f0;padding-top:8px;line-height:1.5}</style>
<main><h1>ConcertHub · локальні журнали</h1>
<p>Фактичний вивід ASP.NET Core з чотирьох тестових запусків. Не Azure Application Insights.</p>"""
    page = browser.new_page(viewport={"width":1110,"height":700})
    page.set_content(doc + "".join(cards) + "</main>")
    capture(page, "04-local-logs")
    page.close()


def main():
    sentinel = "local-fixture-" + uuid4().hex
    with tempfile.TemporaryDirectory(prefix="concerthub-") as td:
        temporary = Path(td)
        app = temporary / "publish"
        run([dotnet, "publish", str(project), "-c", "Release", "-o", str(app)])
        with sync_playwright() as p:
            browser = p.chromium.launch(executable_path=os.getenv("CHROME_BIN"), args=["--no-sandbox"])
            payments = []
            for status, value, approved in [("configured", sentinel, True), ("missing", None, False),
                                             ("whitespace", "   ", False), ("default", " DeFaUlT ", False)]:
                verify(payments, app, temporary, status, value, approved, browser, sentinel)
            log_screenshot(browser, payments)
            browser.close()
    tracked = run(["git", "ls-files", "-z"], cwd=root, stdout=subprocess.PIPE).stdout.split(b"\0")
    for entry in filter(None, tracked):
        file = root / os.fsdecode(entry)
        assert file.name not in {"secrets.json", ".env", "appsettings.Development.json"}, str(file)
        assert sentinel.encode() not in file.read_bytes(), str(file)
    print("PASS configured / missing / whitespace / default, quantities, route, antiforgery, mobile, safe logs and Git files")


if __name__ == "__main__":
    main()

using ConcertHub.Web.Models;
using ConcertHub.Web.Payments;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ConcertHub.Web.Controllers;

[AutoValidateAntiforgeryToken]
public sealed class ConcertsController(PaymentSimulator payments) : Controller
{
    [HttpGet("/")]
    public IActionResult Index() => View(Catalog.Concerts);

    [HttpGet("/tickets/{id}")]
    public IActionResult Checkout([FromRoute] string id) =>
        Catalog.Find(id) is { } concert ? View(new CheckoutView(concert)) : NotFound();

    [HttpPost("/tickets/{id}"), EnableRateLimiting("checkout"), RequestSizeLimit(4096)]
    public IActionResult Pay([FromRoute] string id, [FromForm(Name = "Quantity")] int? quantity)
    {
        var concert = Catalog.Find(id);
        if (concert is null) return NotFound();
        if (!ModelState.IsValid || quantity is not (>= 1 and <= 5))
        {
            ModelState.Clear();
            ModelState.AddModelError("Quantity", "Оберіть від 1 до 5 квитків.");
            Response.StatusCode = 400;
            return View("Checkout", new CheckoutView(concert));
        }
        var approved = payments.TrySimulate(concert);
        if (!approved) Response.StatusCode = 503;
        return View("Result", new PaymentView(concert, quantity.Value, approved,
            approved ? "DEMO-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant() : ""));
    }

    [Route("/error")]
    public IActionResult Error() => Problem("Спробуйте ще раз пізніше.", statusCode: 500);
}

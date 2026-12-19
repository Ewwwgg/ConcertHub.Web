namespace ConcertHub.Web.Models;

public sealed record Concert(string Id, string Artist, string Genre, string Date, string Venue, string City, decimal Price, string Theme);

public sealed record CheckoutView(Concert Concert, int Quantity = 1)
{
    public decimal Total => Concert.Price * Quantity;
}

public sealed record PaymentView(Concert Concert, int Quantity, bool Approved, string Reference)
{
    public decimal Total => Concert.Price * Quantity;
}

public static class Catalog
{
    public static IReadOnlyList<Concert> Concerts { get; } = Array.AsReadOnly(new Concert[]
    {
        new("nichna-hvylia", "Нічна Хвиля", "Електроніка", "23 січня 2027 · 19:00", "Сцена «Сигнал»", "Київ", 620m, "violet"),
        new("dyki-liniyi", "Дикі Лінії", "Інді-рок", "30 січня 2027 · 18:30", "Зала «Дим»", "Львів", 540m, "orange"),
        new("tepli-tony", "Теплі Тони", "Джаз", "6 лютого 2027 · 20:00", "Клуб «Платівка»", "Одеса", 490m, "lime"),
    });

    public static Concert? Find(string id) => Concerts.FirstOrDefault(x => x.Id == id);
}

using Expenses.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Expenses.Infrastructure.Persistence.Configurations;

/// <summary>
/// The initial category taxonomy, upserted by <c>code</c> rather than declared with
/// <c>HasData</c> (D15). Categories are seeded *and* user-editable: `HasData` treats the model as
/// the source of truth, so removing an entry would emit a DELETE and a user's rename would be
/// reverted on the next migration. Upserting by code means a rename survives, a user's own
/// categories survive, and a repeated run changes nothing.
///
/// Content, not structure: adding or renaming an entry here is editing seed data, and only affects
/// databases that have not seen that code before. Synonyms are the exception: they are applied to
/// every system category on every run (see <see cref="ApplySynonyms"/>).
/// </summary>
internal static class CategorySeed
{
    private static readonly (string Code, string Name, string? ParentCode, string Synonyms)[] s_rows =
    [
        ("GROCERIES", "Groceries", null, "namirnice, prehrambeni proizvodi, market, supermarket, kupovina"),
        ("PRODUCE", "Fruit and vegetables", "GROCERIES", "voće, povrće, jabuke, banane, krompir, paradajz, luk, salata"),
        ("BAKERY", "Bakery", "GROCERIES", "hljeb, pecivo, kifla, burek, pita, kroasan, peciva"),
        ("MEAT_FISH", "Meat and fish", "GROCERIES", "meso, piletina, svinjetina, junetina, riba, kobasica, pršut, file"),
        ("DAIRY", "Dairy and eggs", "GROCERIES", "mlijeko, jogurt, sir, jaja, kajmak, pavlaka, maslac, kefir"),
        ("BEVERAGES", "Beverages", "GROCERIES", "voda, sok, kafa, čaj, gazirano piće, mineralna voda, espreso"),
        ("ALCOHOL", "Alcohol", "GROCERIES", "pivo, vino, rakija, viski, vodka, alkoholno piće"),
        ("SNACKS", "Snacks and confectionery", "GROCERIES", "čokolada, keks, smoki, čips, bombone, napolitanke, grickalice, slatkiši"),

        ("DINING", "Eating out", null, "restoran, kafić, hrana van kuće, obrok"),
        ("RESTAURANT", "Restaurant", "DINING", "restoran, ručak, večera, konoba, pica, roštilj"),
        ("CAFE", "Café", "DINING", "kafić, kafa, espreso, kapućino, makijato, poslastičarnica"),
        ("TAKEAWAY", "Takeaway and delivery", "DINING", "dostava, hrana za poneti, brza hrana, sendvič, giros"),

        ("HOUSEHOLD", "Household", null, "domaćinstvo, kućne potrepštine, kuća"),
        ("CLEANING", "Cleaning and laundry", "HOUSEHOLD", "deterdžent, omekšivač, sredstvo za čišćenje, sapun, toalet papir, sunđer"),
        ("KITCHEN", "Kitchen and tableware", "HOUSEHOLD", "posuđe, tanjiri, čaše, šerpa, tava, escajg, folija"),
        ("FURNITURE", "Furniture and furnishings", "HOUSEHOLD", "namještaj, stolica, sto, krevet, dušek, tepih, zavjese"),

        ("HOME", "Home", null, "stan, kuća, stanovanje"),
        ("RENT", "Rent", "HOME", "kirija, zakup, stanarina, najam stana"),
        ("MAINTENANCE", "Repairs and maintenance", "HOME", "popravka, majstor, alat, boja, sijalica, vodoinstalater"),

        ("UTILITIES", "Utilities", null, "režije, računi, komunalije"),
        ("ELECTRICITY", "Electricity and heating", "UTILITIES", "struja, električna energija, grijanje, EPCG, ogrjev"),
        ("WATER", "Water and waste", "UTILITIES", "voda, vodovod, smeće, komunalne usluge, odvoz otpada"),
        ("INTERNET", "Internet", "UTILITIES", "internet, optika, ruter, kablovska"),
        ("MOBILE", "Mobile and telephone", "UTILITIES", "mobilni telefon, dopuna, pretplata, telefon, kredit"),

        ("TRANSPORT", "Transport", null, "prevoz, saobraćaj, putovanje"),
        ("FUEL", "Fuel", "TRANSPORT", "gorivo, benzin, dizel, BMB, eurodizel, pumpa, plin"),
        ("PUBLIC_TRANSPORT", "Public transport", "TRANSPORT", "autobus, gradski prevoz, karta, voz"),
        ("TAXI", "Taxi and ride hailing", "TRANSPORT", "taksi, vožnja, prevoz automobilom"),
        ("VEHICLE", "Vehicle upkeep", "TRANSPORT", "auto, servis, gume, ulje, registracija, parking, pranje auta"),

        ("HEALTH", "Health", null, "zdravlje, ljekar, liječenje"),
        ("PHARMACY", "Pharmacy", "HEALTH", "apoteka, lijek, lijekovi, vitamini, tablete, farmacija"),
        ("MEDICAL", "Medical and dental", "HEALTH", "ljekar, doktor, stomatolog, zubar, pregled, bolnica, analize"),

        ("PERSONAL", "Personal care", null, "kozmetika, šampon, pasta za zube, dezodorans, frizer, krema"),
        ("CLOTHING", "Clothing and footwear", null, "odjeća, obuća, cipele, patike, majica, pantalone, jakna"),

        ("LEISURE", "Leisure", null, "zabava, slobodno vrijeme, razonoda"),
        ("BOOKS", "Books and media", "LEISURE", "knjige, novine, časopis, film, muzika, knjižara"),
        ("SPORTS", "Sport and fitness", "LEISURE", "sport, teretana, fitnes, trening, oprema za sport, bazen"),
        ("TRAVEL", "Travel and accommodation", "LEISURE", "putovanje, hotel, smještaj, avion, karta, apartman"),
        ("SUBSCRIPTIONS", "Subscriptions", "LEISURE", "pretplata, članarina, streaming, aplikacija"),

        ("PETS", "Pets", null, "ljubimac, pas, mačka, hrana za pse, hrana za mačke, veterinar"),
        ("GIFTS", "Gifts and donations", null, "poklon, donacija, cvijeće, čestitka"),
        ("FEES", "Fees and charges", null, "naknada, provizija, taksa, bankarska naknada, kazna"),
        ("OTHER", "Other", null, "ostalo, razno"),
    ];

    public static async Task Apply(ExpensesDbContext context, CancellationToken cancellationToken = default)
    {
        var existing = await context.Categories.ToDictionaryAsync(
            category => category.Code,
            StringComparer.OrdinalIgnoreCase,
            cancellationToken);

        // Parents first and saved before their children, because a child is attached to the parent
        // entity and the parent needs an identifier to be attached to.
        await Insert(context, existing, parented: false, cancellationToken);
        await Insert(context, existing, parented: true, cancellationToken);
        await ApplySynonyms(context, existing, cancellationToken);
    }

    /// <summary>
    /// Synonyms are set on every run, unlike names. Nobody can edit them, so the seed is their only
    /// source and overwriting loses nothing. Setting them every run is also what gives them to a
    /// database seeded before they existed (add-semantic-expense-search D6). Only system categories
    /// are touched, because a user's own category has no entry here.
    /// </summary>
    private static async Task ApplySynonyms(
        ExpensesDbContext context,
        Dictionary<string, Category> existing,
        CancellationToken cancellationToken)
    {
        foreach (var (code, _, _, synonyms) in s_rows)
        {
            if (existing.TryGetValue(code, out var category) && category.IsSystem && category.Synonyms != synonyms)
            {
                category.SetSynonyms(synonyms);
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private static async Task Insert(
        ExpensesDbContext context,
        Dictionary<string, Category> existing,
        bool parented,
        CancellationToken cancellationToken)
    {
        bool added = false;

        foreach (var (code, name, parentCode, _) in s_rows.Where(row => (row.ParentCode is not null) == parented))
        {
            // A code that is already there is left exactly as it is: its name may be the user's,
            // and this run has nothing to say about it.
            if (existing.ContainsKey(code))
            {
                continue;
            }

            var parent = parentCode is null ? null : existing.GetValueOrDefault(parentCode);
            var category = Category.Create(code, name, parent, isSystem: true);

            context.Categories.Add(category);
            existing[code] = category;
            added = true;
        }

        if (added)
        {
            await context.SaveChangesAsync(cancellationToken);
        }
    }
}

using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;

// Konfiguracja
var dataPath = @"c:\Users\karol\P3Proj\CitiBikeLINQ\2013-citibike-tripdata\2013-citibike-tripdata";
int maxRecords = 50000;

// Wczytywanie danych
Console.WriteLine("CitiBike 2013 - Analiza LINQ");
Console.WriteLine("============================\n");

if (!Directory.Exists(dataPath))
{
    Console.WriteLine($"Blad: Nie znaleziono katalogu: {dataPath}");
    return;
}

Console.WriteLine($"Ladowanie danych z: {dataPath}");
var trips = LoadTrips(dataPath, maxRecords);

if (trips.Count == 0)
{
    Console.WriteLine("Blad: Brak danych!");
    return;
}

Console.WriteLine($"Wczytano {trips.Count:N0} rekordow\n");

// ZAPYTANIE 1: Zagniezdzone grupowanie
Console.WriteLine("--- ZAPYTANIE 1: Zagniezdzone grupowanie ---");
Console.WriteLine("Top 5 stacji startowych i ich najpopularniejsze destynacje\n");

var q1 = trips
    .Where(t => t.StartStationId.HasValue && t.EndStationId.HasValue)
    .GroupBy(t => new { t.StartStationId, t.StartStationName })
    .OrderByDescending(g => g.Count())
    .Take(5)
    .Select(g => new
    {
        Station = g.Key.StartStationName,
        Total = g.Count(),
        TopDest = g.GroupBy(t => t.EndStationName)
                   .OrderByDescending(x => x.Count())
                   .Take(3)
                   .Select(x => new { Name = x.Key, Count = x.Count() })
    });

foreach (var s in q1)
{
    Console.WriteLine($"{s.Station} ({s.Total} przejazdow)");
    foreach (var d in s.TopDest)
        Console.WriteLine($"  -> {d.Name}: {d.Count}");
}

// ZAPYTANIE 2: Agregacje warunkowe
Console.WriteLine("\n--- ZAPYTANIE 2: Agregacje warunkowe ---");
Console.WriteLine("Analiza godzinowa (szczyt vs poza szczytem)\n");

var q2 = trips
    .GroupBy(t => t.StartTime.Hour)
    .Select(g => new
    {
        Hour = g.Key,
        Total = g.Count(),
        AvgMin = g.Average(t => t.TripDuration / 60.0),
        Subscribers = g.Count(t => t.UserType == "Subscriber"),
        IsPeak = (g.Key >= 7 && g.Key <= 9) || (g.Key >= 17 && g.Key <= 19)
    })
    .OrderByDescending(h => h.Total)
    .Take(10);

Console.WriteLine("Godz | Przejazdy | Sr.min | Subskr | Szczyt");
foreach (var h in q2)
    Console.WriteLine($"{h.Hour:D2}:00 | {h.Total,9} | {h.AvgMin,6:F1} | {h.Subscribers,6} | {(h.IsPeak ? "TAK" : "NIE")}");

// ZAPYTANIE 3: ToLookup i Distinct
Console.WriteLine("\n--- ZAPYTANIE 3: ToLookup i Distinct ---");
Console.WriteLine("Najbardziej obciazone rowery\n");

var bikeLookup = trips.ToLookup(t => t.BikeId);
var q3 = trips
    .GroupBy(t => t.BikeId)
    .OrderByDescending(g => g.Count())
    .Take(10)
    .Select(g => new
    {
        BikeId = g.Key,
        Trips = g.Count(),
        Hours = g.Sum(t => t.TripDuration) / 3600.0,
        UniqueRoutes = bikeLookup[g.Key]
            .Select(t => (t.StartStationId, t.EndStationId))
            .Distinct()
            .Count()
    });

Console.WriteLine("Rower    | Przejazdy | Godziny | Unik.trasy");
foreach (var b in q3)
    Console.WriteLine($"{b.BikeId,8} | {b.Trips,9} | {b.Hours,7:F1} | {b.UniqueRoutes,10}");

// ZAPYTANIE 4: Let (via Select) - Analiza pokolen
Console.WriteLine("\n--- ZAPYTANIE 4: Let (via Select) ---");
Console.WriteLine("Analiza pokolen uzytkownikow\n");

var q4 = trips
    .Where(t => t.BirthYear.HasValue && t.BirthYear > 1900)
    .Select(t => new { Trip = t, Gen = GetGeneration(t.BirthYear!.Value) })
    .GroupBy(x => x.Gen)
    .Select(g => new
    {
        Generation = g.Key,
        Count = g.Count(),
        AvgDuration = g.Average(x => x.Trip.TripDuration / 60.0),
        MalePct = g.Count(x => x.Trip.Gender == 1) * 100.0 / g.Count()
    })
    .OrderByDescending(x => x.Count);

Console.WriteLine("Pokolenie     | Liczba | Sr.min | Mezczyzni%");
foreach (var g in q4)
    Console.WriteLine($"{g.Generation,-13} | {g.Count,6} | {g.AvgDuration,6:F1} | {g.MalePct,10:F1}%");

// ZAPYTANIE 5: Cross Join (from...from)
Console.WriteLine("\n--- ZAPYTANIE 5: Cross Join ---");
Console.WriteLine("Macierz przejazdow Top5 x Top5 stacji\n");

var topStart = trips.Where(t => t.StartStationId.HasValue)
    .GroupBy(t => t.StartStationName).OrderByDescending(g => g.Count())
    .Take(5).Select(g => g.Key).ToList();

var topEnd = trips.Where(t => t.EndStationId.HasValue)
    .GroupBy(t => t.EndStationName).OrderByDescending(g => g.Count())
    .Take(5).Select(g => g.Key).ToList();

var q5 = from s in topStart
         from e in topEnd
         let cnt = trips.Count(t => t.StartStationName == s && t.EndStationName == e)
         where cnt > 0
         select new { Start = s, End = e, Count = cnt };

foreach (var grp in q5.GroupBy(x => x.Start))
{
    Console.WriteLine($"[{grp.Key.Substring(0, Math.Min(25, grp.Key.Length))}]");
    foreach (var r in grp.OrderByDescending(x => x.Count).Take(3))
        Console.WriteLine($"  -> {r.End.Substring(0, Math.Min(20, r.End.Length))}: {r.Count}");
}

// ZAPYTANIE 6: Podzapytania i percentyle
Console.WriteLine("\n--- ZAPYTANIE 6: Podzapytania i percentyle ---");
Console.WriteLine("Ranking stacji vs srednia/mediana\n");

var stationStats = trips.Where(t => t.StartStationId.HasValue)
    .GroupBy(t => t.StartStationName)
    .Select(g => new { Station = g.Key, Count = g.Count() })
    .ToList();

var avg = stationStats.Average(s => s.Count);
var sorted = stationStats.Select(s => s.Count).OrderBy(x => x).ToList();
var median = sorted[sorted.Count / 2];

var q6 = stationStats
    .Select(s => new
    {
        s.Station,
        s.Count,
        VsAvg = s.Count - avg,
        Percentile = stationStats.Count(x => x.Count < s.Count) * 100.0 / stationStats.Count
    })
    .OrderByDescending(s => s.Count)
    .Take(10);

Console.WriteLine("Stacja                      | Przejazdy | vs Srednia | Percentyl");
foreach (var s in q6)
{
    var name = s.Station.Length > 27 ? s.Station.Substring(0, 27) : s.Station;
    Console.WriteLine($"{name,-27} | {s.Count,9} | {s.VsAvg,+10:F0} | {s.Percentile,8:F1}%");
}
Console.WriteLine($"\nSrednia: {avg:F0}, Mediana: {median}");

// ZAPYTANIE 7: Wielopoziomowe grupowanie
Console.WriteLine("\n--- ZAPYTANIE 7: Wielopoziomowe grupowanie ---");
Console.WriteLine("Dzien tygodnia -> Typ uzytkownika -> Plec\n");

var q7 = trips
    .GroupBy(t => t.StartTime.DayOfWeek)
    .Select(day => new
    {
        Day = day.Key,
        Total = day.Count(),
        ByType = day.GroupBy(t => t.UserType)
            .Select(ut => new
            {
                Type = ut.Key,
                Count = ut.Count(),
                ByGender = ut.GroupBy(t => t.Gender)
                    .Select(g => new { Gender = g.Key, Count = g.Count() })
                    .OrderByDescending(g => g.Count)
            })
            .OrderByDescending(ut => ut.Count)
    })
    .OrderBy(d => (int)d.Day);

foreach (var day in q7)
{
    Console.WriteLine($"\n{GetDayName(day.Day)} ({day.Total} przejazdow)");
    foreach (var ut in day.ByType)
    {
        Console.WriteLine($"  {ut.Type}: {ut.Count}");
        foreach (var g in ut.ByGender)
            Console.WriteLine($"    - {GetGenderName(g.Gender)}: {g.Count}");
    }
}

Console.WriteLine("\n============================");
Console.WriteLine("Koniec analizy");

// Funkcje pomocnicze

static List<BikeTrip> LoadTrips(string path, int max)
{
    var result = new List<BikeTrip>();
    var files = Directory.GetFiles(path, "*.csv", SearchOption.TopDirectoryOnly)
        .Where(f => !f.Contains("MACOSX")).OrderBy(f => f);

    var config = new CsvConfiguration(CultureInfo.InvariantCulture)
    {
        HasHeaderRecord = true,
        MissingFieldFound = null,
        BadDataFound = null
    };

    foreach (var file in files)
    {
        if (result.Count >= max) break;
        Console.WriteLine($"  {Path.GetFileName(file)}...");
        try
        {
            using var reader = new StreamReader(file);
            using var csv = new CsvReader(reader, config);
            csv.Context.RegisterClassMap<BikeTripMap>();
            result.AddRange(csv.GetRecords<BikeTrip>().Take(max - result.Count));
        }
        catch { }
    }
    return result;
}

static string GetGeneration(int year) => year switch
{
    <= 1945 => "Silent Gen",
    <= 1964 => "Baby Boomers",
    <= 1980 => "Gen X",
    <= 1996 => "Millennials",
    _ => "Gen Z"
};

static string GetGenderName(int g) => g switch { 1 => "M", 2 => "K", _ => "?" };

static string GetDayName(DayOfWeek d) => d switch
{
    DayOfWeek.Monday => "Poniedzialek",
    DayOfWeek.Tuesday => "Wtorek",
    DayOfWeek.Wednesday => "Sroda",
    DayOfWeek.Thursday => "Czwartek",
    DayOfWeek.Friday => "Piatek",
    DayOfWeek.Saturday => "Sobota",
    DayOfWeek.Sunday => "Niedziela",
    _ => d.ToString()
};

// Model danych

class BikeTrip
{
    public int TripDuration { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime StopTime { get; set; }
    public int? StartStationId { get; set; }
    public string StartStationName { get; set; } = "";
    public int? EndStationId { get; set; }
    public string EndStationName { get; set; } = "";
    public int BikeId { get; set; }
    public string UserType { get; set; } = "";
    public int? BirthYear { get; set; }
    public int Gender { get; set; }
}

class BikeTripMap : ClassMap<BikeTrip>
{
    public BikeTripMap()
    {
        Map(m => m.TripDuration).Name("tripduration");
        Map(m => m.StartTime).Name("starttime");
        Map(m => m.StopTime).Name("stoptime");
        Map(m => m.StartStationId).Name("start station id").TypeConverterOption.NullValues("NULL", "\\N", "");
        Map(m => m.StartStationName).Name("start station name");
        Map(m => m.EndStationId).Name("end station id").TypeConverterOption.NullValues("NULL", "\\N", "");
        Map(m => m.EndStationName).Name("end station name");
        Map(m => m.BikeId).Name("bikeid");
        Map(m => m.UserType).Name("usertype");
        Map(m => m.BirthYear).Name("birth year").TypeConverterOption.NullValues("NULL", "\\N", "");
        Map(m => m.Gender).Name("gender");
    }
}

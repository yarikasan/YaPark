using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace YaPark;

public class Visit
{
    public string Plate { get; set; }
    public string Kind { get; set; }
    public int Spot { get; set; }
    public DateTime Entry { get; set; }
    public DateTime? Exit { get; set; }
    public decimal Cost { get; set; }
}

public record Report(int Entries, int Exits, decimal Revenue, double Load,
                     SortedDictionary<DateTime, decimal> Days);

public class Parking
{
    public const int TotalSpots = 30;
    public const int FreeMinutes = 15;
    public const decimal HourPrice = 1000;
    public const decimal DayMax = 10000;
    public static readonly Dictionary<string, decimal> Kinds = new()
        { ["Легковой"] = 1m, ["Мотоцикл"] = 0.5m, ["Грузовой"] = 2m };

    private readonly string path;
    public List<Visit> Visits { get; }

    public Parking(string path)
    {
        this.path = path;
        Visits = File.Exists(path)
            ? JsonSerializer.Deserialize<List<Visit>>(File.ReadAllText(path))
            : new List<Visit>();
    }

    private void Save() => File.WriteAllText(path, JsonSerializer.Serialize(Visits));

    public static string Normalize(string plate)
    {
        plate = Regex.Replace(plate, @"\s+", "").ToUpper();
        if (!Regex.IsMatch(plate, @"^[0-9A-ZА-ЯЁІ-]{1,10}$"))
            throw new ArgumentException("Некорректный номер (1–10 букв, цифр или дефисов)");
        return plate;
    }

    public static decimal CalcCost(DateTime entry, DateTime exit, string kind)
    {
        TimeSpan time = exit - entry;
        if (time.TotalMinutes <= FreeMinutes) return 0;
        decimal hours = (decimal)Math.Ceiling((time - TimeSpan.FromDays(time.Days)).TotalHours);
        return (time.Days * DayMax + Math.Min(hours * HourPrice, DayMax)) * Kinds[kind];
    }

    public Visit Active(int spot) => Visits.Find(v => v.Exit == null && v.Spot == spot);

    public int Occupied => Visits.Count(v => v.Exit == null);

    public int Enter(string plate, string kind, int wanted = 0)
    {
        plate = Normalize(plate);
        if (Visits.Any(v => v.Exit == null && v.Plate == plate))
            throw new ArgumentException("Этот автомобиль уже на парковке");
        var free = Enumerable.Range(1, TotalSpots).Where(n => Active(n) == null).ToList();
        if (free.Count == 0) throw new ArgumentException("Свободных мест нет");
        int spot = free.Contains(wanted) ? wanted : free[0];
        Visits.Add(new Visit { Plate = plate, Kind = kind, Spot = spot, Entry = DateTime.Now });
        Save();
        return spot;
    }

    public Visit Find(string plate)
    {
        plate = Normalize(plate);
        return Visits.Find(v => v.Exit == null && v.Plate == plate)
            ?? throw new ArgumentException("Автомобиль не найден на парковке");
    }

    public void Leave(Visit visit, DateTime time)
    {
        visit.Cost = CalcCost(visit.Entry, time, visit.Kind);
        visit.Exit = time;
        Save();
    }

    public IEnumerable<Visit> Search(string text) => Visits
        .Where(v => v.Plate.Contains(text.Replace(" ", "").ToUpper()))
        .Reverse();

    public Report MakeReport(DateTime start, DateTime end)
    {
        DateTime a = start.Date, b = end.Date.AddDays(1);
        if (b <= a) throw new ArgumentException("Начало периода позже конца");
        DateTime until = b < DateTime.Now ? b : DateTime.Now;
        var days = new SortedDictionary<DateTime, decimal>();
        for (var d = a; d < b; d = d.AddDays(1)) days[d] = 0;
        int entries = 0, exits = 0;
        double busy = 0;
        foreach (var v in Visits)
        {
            if (v.Entry >= a && v.Entry < b) entries++;
            if (v.Exit is DateTime x && x >= a && x < b) { exits++; days[x.Date] += v.Cost; }
            DateTime begin = v.Entry > a ? v.Entry : a;
            DateTime finish = v.Exit is DateTime e && e < until ? e : until;
            if (finish > begin) busy += (finish - begin).TotalSeconds;
        }
        double total = (until - a).TotalSeconds * TotalSpots;
        return new Report(entries, exits, days.Values.Sum(),
                          total > 0 ? 100 * busy / total : 0, days);
    }

    public void ExportCsv(string file)
    {
        var lines = new List<string> { "Номер;Тип;Место;Въезд;Выезд;Стоимость" };
        lines.AddRange(Search("").Select(v =>
            $"{v.Plate};{v.Kind};{v.Spot};{v.Entry:g};{v.Exit:g};{v.Cost}"));
        File.WriteAllLines(file, lines, new UTF8Encoding(true));
    }
}

using System.Globalization;
using Billing.Domain;
using RevenueReport;

Console.OutputEncoding = System.Text.Encoding.UTF8;

string? todayArg = GetOption(args, "--today");
string? periodArg = GetOption(args, "--period");
string dealsDir = GetOption(args, "--deals") ?? Path.Combine(AppContext.BaseDirectory, "deals");

if (todayArg is null || periodArg is null)
{
    Console.Error.WriteLine(
        "usage: dotnet run --project RevenueReport -- --today <yyyy-MM-dd> --period <q1-4-YYYY|fy-YYYY> [--deals <dir>]");
    return 1;
}

DateOnly today;
Period period;
try
{
    today = DateOnly.ParseExact(todayArg, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    period = Period.Parse(periodArg);
}
catch (FormatException ex)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 1;
}

if (!Directory.Exists(dealsDir))
{
    Console.Error.WriteLine($"error: deals directory not found: {dealsDir}");
    return 1;
}

List<Deal> deals = Directory.EnumerateFiles(dealsDir, "*.json")
    .OrderBy(path => path)
    .Select(DealLoader.Load)
    .ToList();

PeriodReport report = PortfolioReporter.Build(deals, period, today);
ReportPrinter.Print(Console.Out, report);
return 0;

// Minimal flag reader: the value after "--name", or null if the flag is absent.
static string? GetOption(string[] args, string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

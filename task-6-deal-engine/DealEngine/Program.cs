using Billing.Domain;
using DealEngine;

Console.OutputEncoding = System.Text.Encoding.UTF8; // the basis lines use × and →

if (args.Length == 0)
{
    Console.Error.WriteLine(
        "usage: dotnet run --project DealEngine -- <deal.json> [more.json ...] [--summary]");
    return 1;
}

bool summary = args.Contains("--summary");
// Anything that isn't a --flag is a deal file path.
string[] files = args.Where(a => !a.StartsWith("--")).ToArray();

foreach (string file in files)
{
    Deal deal = DealLoader.Load(file);
    DealResult result = DealEvaluator.Evaluate(deal);

    if (summary)
    {
        DealPrinter.PrintSummary(Console.Out, result);
    }
    else
    {
        DealPrinter.PrintFull(Console.Out, result);
    }
}

return 0;

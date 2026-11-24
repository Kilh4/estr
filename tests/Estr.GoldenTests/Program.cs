using Estr.GoldenTests;

try
{
    var root = GoldenCaseRunner.FindRepoRoot(AppContext.BaseDirectory);
    var report = GoldenCaseRunner.Run(Path.Combine(root, "golden"), OperationCatalog.Implemented);
    foreach (var line in report.Lines)
    {
        Console.WriteLine(line);
    }

    Console.WriteLine($"golden: {report.Passed} passed, {report.Failed} failed, {report.Pending} pending (needs_example), {report.Total} cases");
    return report.Failed == 0 && report.Passed > 0 ? 0 : 1;
}
catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
{
    Console.Error.WriteLine("golden runner crashed: " + ex.Message);
    return 2;
}

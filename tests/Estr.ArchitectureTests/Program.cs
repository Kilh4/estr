return await Estr.TestHarness.Runner.RunAsync(typeof(Estr.ArchitectureTests.Repo).Assembly, Console.Out).ConfigureAwait(false);

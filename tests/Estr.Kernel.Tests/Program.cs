return await Estr.TestHarness.Runner.RunAsync(typeof(Estr.Kernel.Tests.MoneyTests).Assembly, Console.Out).ConfigureAwait(false);

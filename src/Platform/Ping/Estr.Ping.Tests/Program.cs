return await Estr.TestHarness.Runner.RunAsync(typeof(Estr.Ping.Tests.CreatePingHandlerTests).Assembly, Console.Out).ConfigureAwait(false);

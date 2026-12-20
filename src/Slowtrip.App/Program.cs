using Slowtrip.Sim;

var clock = new SimClock(1.0 / 60.0);
Console.WriteLine($"slowtrip — sim step {clock.Step * 1000:F2} ms");

```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10075)
Intel Core i5-10505 CPU 3.20GHz (Max: 3.19GHz), 1 CPU, 12 logical and 6 physical cores
.NET SDK 10.0.404
  [Host]   : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3
  ShortRun : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3

Job=ShortRun  IterationCount=3  LaunchCount=1
WarmupCount=3

```
| Method          | Mean     | Error     | StdDev    | Ratio | Allocated | Alloc Ratio |
|---------------- |---------:|----------:|----------:|------:|----------:|------------:|
| SkiaCpu         | 5.432 ms | 0.6762 ms | 0.0371 ms |  1.00 |      26 B |        1.00 |
| WebGpuCompleted | 1.348 ms | 0.7406 ms | 0.0406 ms |  0.25 |       7 B |        0.27 |

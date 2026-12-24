```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10075)
Intel Core i5-10505 CPU 3.20GHz (Max: 3.19GHz), 1 CPU, 12 logical and 6 physical cores
.NET SDK 10.0.404
  [Host]   : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3
  ShortRun : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3

Job=ShortRun  IterationCount=3  LaunchCount=1
WarmupCount=3

```
| Method               | Width | GlyphCount | Mean       | Error    | StdDev   | Allocated |
|--------------------- |------ |----------- |-----------:|---------:|---------:|----------:|
| **EncodeSubmitComplete** | **1280**  | **256**        |   **648.7 μs** | **476.9 μs** | **26.14 μs** |         **-** |
| **EncodeSubmitComplete** | **1280**  | **4096**       | **1,641.0 μs** | **257.7 μs** | **14.13 μs** |      **48 B** |
| **EncodeSubmitComplete** | **3840**  | **256**        |   **579.0 μs** | **747.7 μs** | **40.98 μs** |         **-** |
| **EncodeSubmitComplete** | **3840**  | **4096**       | **1,382.3 μs** | **215.7 μs** | **11.82 μs** |         **-** |

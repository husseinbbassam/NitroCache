using BenchmarkDotNet.Running;
using NitroCache.Benchmarks;

BenchmarkSwitcher.FromAssembly(typeof(CachingBenchmarks).Assembly).Run(args);

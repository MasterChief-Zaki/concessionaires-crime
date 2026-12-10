using System;
using System.IO;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public sealed class CaseStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "concessionaire-cases-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static GeneratedCase Sample() => CaseSamples.ValidCase(CaseSamples.Template()) with
    {
        CreatedAt = new DateTimeOffset(2026, 12, 10, 9, 30, 5, TimeSpan.Zero),
    };

    [Fact]
    public void Store_round_trips_case()
    {
        var store = new CaseStore(_directory);
        var original = Sample();

        var path = store.Save(original);
        var copy = store.Load(path);

        Assert.Equal(Path.Combine(_directory, "case-20261210-093005.json"), path);
        Assert.Equal(CaseJson.Serialize(original), CaseJson.Serialize(copy));
    }

    [Fact]
    public void Saving_twice_in_one_second_keeps_both()
    {
        var store = new CaseStore(_directory);

        var first = store.Save(Sample());
        var second = store.Save(Sample() with { Topic = "Volcanoes" });

        Assert.NotEqual(first, second);
        Assert.Equal("Tides", store.Load(first).Topic);
        Assert.Equal("Volcanoes", store.Load(second).Topic);
    }
}

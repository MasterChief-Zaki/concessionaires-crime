using System;
using Concessionaire.Core.Content;
using Xunit;

namespace Concessionaire.Core.Tests;

public class CsvTableTests
{
    [Fact]
    public void ParsesQuotedFieldsWithCommasQuotesAndNewlines()
    {
        var rows = CsvTable.Parse("a,\"b, c\",\"say \"\"hi\"\"\"\r\nx,\"line1\nline2\",z\n");

        Assert.Equal(2, rows.Count);
        Assert.Equal(["a", "b, c", "say \"hi\""], rows[0]);
        Assert.Equal(["x", "line1\nline2", "z"], rows[1]);
    }

    [Fact]
    public void StripsByteOrderMarkAndKeepsTrailingEmptyField()
    {
        var rows = CsvTable.Parse("﻿keys,en\nk,");

        Assert.Equal(["keys", "en"], rows[0]);
        Assert.Equal(["k", string.Empty], rows[1]);
    }

    [Fact]
    public void RejectsUnterminatedQuote()
    {
        Assert.Throws<FormatException>(() => CsvTable.Parse("a,\"oops\n"));
    }
}

using System.Text;
using System.Text.Json;
using Thirdkey.Engine.Store;

namespace Thirdkey.Engine.Tests;

public sealed class AllowedFoldersFileTests
{
    private static readonly string[] Protected = [@"C:\Windows", @"C:\Users"];

    private static IReadOnlyList<string> Read(string json) =>
        AllowedFoldersFile.Read(Encoding.UTF8.GetBytes(json), Protected).All;

    [Fact]
    public void WhatIsWrittenIsRead() =>
        Assert.Equal([@"D:\", @"E:\Photos"], AllowedFoldersFile.Read(AllowedFoldersFile.Write([@"D:\", @"E:\Photos"]), Protected).All);

    [Fact]
    public void AFolderThatWouldNotBeAllowedTodayIsLeftOut() =>
        Assert.Equal(
            [@"D:\Work"],
            Read("""["C:\\Windows", "C:\\", "\\\\server\\share", null, "", "D:/Work/", "d:\\work"]"""));

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    public void AnEmptyListAllowsNothing(string json) => Assert.Empty(Read(json));

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[1]")]
    public void DamagedContentIsReportedNotGuessedAt(string json) =>
        Assert.ThrowsAny<JsonException>(() => Read(json));
}

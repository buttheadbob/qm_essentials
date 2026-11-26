using ServerPlugin.Features.Administration;
using Xunit;

namespace Essentials.Tests;

public class CommandPathTests
{
    [Theory]
    [InlineData("!ess admin fixship id 123", new[] { "admin", "fixship", "id", "123" })]
    [InlineData("!ess fixship My Ship", new[] { "fixship", "My", "Ship" })]
    [InlineData("!ess admin", new[] { "admin" })]
    [InlineData("!fixship", new[] { "fixship" })]
    public void Path_drops_root_and_prefix(string line, string[] expected)
    {
        Assert.True(CommandPermissions.TryGetPath(line, out string[] path));
        Assert.Equal(expected, path);
    }

    [Theory]
    [InlineData("")]
    [InlineData("!help")]
    [InlineData("!ess help")]
    [InlineData("!ess help admin fixship")]
    public void Help_is_never_restricted(string line)
    {
        Assert.False(CommandPermissions.TryGetPath(line, out _));
    }

    [Theory]
    [InlineData("admin fixship", new[] { "admin", "fixship", "id", "1" }, true)]
    [InlineData("admin fixship", new[] { "admin", "fixshipmod" }, false)]
    [InlineData("admin *", new[] { "admin", "anything", "else" }, true)]
    [InlineData("admin *", new[] { "fixship" }, false)]
    [InlineData("*", new[] { "anything" }, true)]
    [InlineData("fixship", new[] { "fixship" }, true)]
    [InlineData("fixship transfer", new[] { "fixship" }, false)]
    public void Rule_matches_whole_words_only(string rule, string[] path, bool expected)
    {
        Assert.Equal(expected, CommandPermissions.MatchesCommand(rule, path));
    }

    [Theory]
    [InlineData("admin fixship", 2)]
    [InlineData("admin *", 1)]
    [InlineData("*", 0)]
    public void Specificity_counts_concrete_tokens(string rule, int expected)
    {
        Assert.Equal(expected, CommandPermissions.Specificity(rule));
    }
}

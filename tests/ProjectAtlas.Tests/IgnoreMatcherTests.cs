using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class IgnoreMatcherTests
{
    [Fact]
    public void Ignores_default_directories_at_any_depth()
    {
        var rules = DefaultIgnoreRules.Patterns
            .Select(pattern => new IgnoreRule
            {
                Id = Guid.NewGuid(),
                Pattern = pattern,
                IsBuiltIn = true,
                IsEnabled = true
            })
            .ToList();
        var matcher = new IgnoreMatcher(rules);

        Assert.True(matcher.IsIgnored(@"src\node_modules\package\index.js", false));
        Assert.True(matcher.IsIgnored(@"venv\Lib\site-packages", true));
        Assert.True(matcher.IsIgnored(@"examples\demo-app", true));
        Assert.True(matcher.IsIgnored(@"samples\sdk-demo", true));
        Assert.True(matcher.IsIgnored(@"tests\unit", true));
        Assert.False(matcher.IsIgnored(@"src\main.py", false));
    }

    [Fact]
    public void Supports_negated_rules()
    {
        var matcher = new IgnoreMatcher(
        [
            new IgnoreRule { Pattern = "build", IsEnabled = true },
            new IgnoreRule { Pattern = "!build/keep", IsEnabled = true }
        ]);

        Assert.True(matcher.IsIgnored("build/output.dll", false));
        Assert.False(matcher.IsIgnored("build/keep/file.txt", false));
    }

    [Fact]
    public void Supports_root_relative_reinclude_rules()
    {
        var rootId = Guid.NewGuid();
        var matcher = new IgnoreMatcher(
        [
            new IgnoreRule { Pattern = "node_modules", IsEnabled = true },
            new IgnoreRule
            {
                RootId = rootId,
                Pattern = "!ProjectA/node_modules/keep",
                IsEnabled = true
            }
        ],
        rootId,
        "ProjectA");

        Assert.True(matcher.IsIgnored("node_modules", true));
        Assert.True(matcher.IsIgnored("node_modules/drop", true));
        Assert.False(matcher.IsIgnored("node_modules/keep", true));
    }
}

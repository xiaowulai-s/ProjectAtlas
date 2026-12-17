using Microsoft.Data.Sqlite;
using ProjectAtlas.Infrastructure.Data;

namespace ProjectAtlas.Tests;

public sealed class IgnoreRuleRepositoryTests
{
    [Fact]
    public async Task Adds_toggles_and_deletes_custom_rules()
    {
        using var directory = new TestDirectory();
        var databasePath = System.IO.Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();

        await repository.AddIgnoreRuleAsync("*.tmp");
        var rule = Assert.Single(
            await repository.GetIgnoreRulesAsync(),
            item => item.Pattern == "*.tmp");
        Assert.False(rule.IsBuiltIn);
        Assert.True(rule.IsEnabled);

        await repository.SetIgnoreRuleEnabledAsync(rule.Id, false);
        rule = Assert.Single(
            await repository.GetIgnoreRulesAsync(),
            item => item.Id == rule.Id);
        Assert.False(rule.IsEnabled);

        await repository.DeleteIgnoreRuleAsync(rule.Id);
        Assert.DoesNotContain(
            await repository.GetIgnoreRulesAsync(),
            item => item.Id == rule.Id);

        SqliteConnection.ClearAllPools();
    }
}

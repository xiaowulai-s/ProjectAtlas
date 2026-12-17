using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.ViewModels;

public sealed class IgnoreRuleItemViewModel
{
    public IgnoreRuleItemViewModel(IgnoreRule rule, string? rootName)
    {
        Rule = rule;
        RootName = rootName;
    }

    public IgnoreRule Rule { get; }

    public string? RootName { get; }

    public string Pattern => Rule.Pattern;

    public string ScopeText => RootName is null ? "全部根目录" : $"根目录：{RootName}";

    public string SourceText => Rule.IsBuiltIn ? "系统默认" : "自定义";

    public string StateText => Rule.IsEnabled ? "已启用" : "已禁用";
}

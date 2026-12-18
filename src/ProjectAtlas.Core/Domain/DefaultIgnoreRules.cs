namespace ProjectAtlas.Core.Domain;

public static class DefaultIgnoreRules
{
    public static readonly IReadOnlyList<string> Patterns =
    [
        ".git",
        "node_modules",
        "venv",
        ".venv",
        "__pycache__",
        "build",
        "dist",
        "bin",
        "obj",
        "target",
        ".idea",
        ".vs",
        ".next",
        ".nuxt",
        "coverage",
        ".cache",
        "cache",
        ".pytest_cache",
        ".mypy_cache",
        "packages",
        "site-packages",
        ".legacy-backup",
        "samples",
        "sample",
        "examples",
        "example",
        "demos",
        "demo",
        "tests",
        "test"
    ];
}

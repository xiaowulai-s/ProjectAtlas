namespace ProjectAtlas.Core.Abstractions;

public interface ISecretStore
{
    string? Get(string key);

    void Save(string key, string value);

    void Delete(string key);

    bool Has(string key) => !string.IsNullOrWhiteSpace(Get(key));
}

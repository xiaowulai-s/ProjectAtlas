using LibGit2Sharp;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Infrastructure.Scanning;

public sealed class GitInfoReader : IGitInfoReader
{
    public GitInfo Read(string projectPath)
    {
        try
        {
            if (!Repository.IsValid(projectPath))
            {
                return new GitInfo { IsRepository = false };
            }

            using var repository = new Repository(projectPath);
            var head = repository.Head;
            var tip = head.Tip;
            var remote = repository.Network.Remotes.FirstOrDefault()?.Url ?? string.Empty;
            var status = repository.RetrieveStatus(new StatusOptions());

            return new GitInfo
            {
                IsRepository = true,
                Branch = head.FriendlyName,
                LastCommitSha = tip?.Sha ?? string.Empty,
                LastCommitMessage = tip?.MessageShort ?? string.Empty,
                LastCommitAt = tip?.Author.When,
                RemoteUrl = remote,
                IsDirty = status.IsDirty
            };
        }
        catch
        {
            return new GitInfo { IsRepository = false };
        }
    }
}

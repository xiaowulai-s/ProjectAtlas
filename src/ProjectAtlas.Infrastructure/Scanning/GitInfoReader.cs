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
            var upstream = head.TrackedBranch;
            var ahead = 0;
            var behind = 0;
            if (upstream is not null && head.Tip is not null && upstream.Tip is not null)
            {
                var divergence = repository.ObjectDatabase.CalculateHistoryDivergence(
                    head.Tip,
                    upstream.Tip);
                ahead = divergence.AheadBy ?? 0;
                behind = divergence.BehindBy ?? 0;
            }

            var recentCommits = repository.Commits
                .QueryBy(new CommitFilter
                {
                    IncludeReachableFrom = head
                })
                .Take(10)
                .Select(commit => new GitCommitSummary
                {
                    Sha = commit.Sha,
                    ShortSha = commit.Sha.Length > 7 ? commit.Sha[..7] : commit.Sha,
                    Message = commit.MessageShort,
                    Author = commit.Author.Name,
                    CommittedAt = commit.Author.When
                })
                .ToList();

            return new GitInfo
            {
                IsRepository = true,
                Branch = head.FriendlyName,
                LastCommitSha = tip?.Sha ?? string.Empty,
                LastCommitMessage = tip?.MessageShort ?? string.Empty,
                LastCommitAt = tip?.Author.When,
                RemoteUrl = remote,
                IsDirty = status.IsDirty,
                AheadCount = ahead,
                BehindCount = behind,
                UpstreamBranch = upstream?.FriendlyName ?? string.Empty,
                IsDetachedHead = repository.Info.IsHeadDetached,
                RecentCommits = recentCommits
            };
        }
        catch
        {
            return new GitInfo { IsRepository = false };
        }
    }
}

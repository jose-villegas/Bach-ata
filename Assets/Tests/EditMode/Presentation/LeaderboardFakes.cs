using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LunarDeploy.Presentation.Hud;
using Shared.Leaderboards;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>A leaderboard service whose answers the test gives, now or later.</summary>
    internal sealed class FakeLeaderboardService : ILeaderboardService
    {
        public readonly List<(LeaderboardTarget Target, long Score)> Submitted = new();
        public readonly List<LeaderboardTarget> Loaded = new();
        public readonly Queue<TaskCompletionSource<LeaderboardPage>> PendingLoads = new();
        public readonly Queue<TaskCompletionSource<bool>> PendingSubmits = new();

        public bool Board = true;
        public bool SubmitSucceeds = true;
        public bool HoldSubmits;
        public bool HoldLoads;
        public bool SignInSucceeds;
        public int SignIns;
        public Exception SubmitThrows;
        public Func<LeaderboardTarget, LeaderboardPage> Page = _ => LeaderboardSetup.SamplePage(20);

        private bool signedIn;

        public event Action<bool> SignedInChanged;

        public bool HasBoard => Board;

        public bool SignedIn => signedIn;

        public void SetSignedIn(bool value)
        {
            signedIn = value;
            SignedInChanged?.Invoke(value);
        }

        public Task<bool> SignInAsync(CancellationToken ct)
        {
            SignIns++;
            if (SignInSucceeds)
            {
                SetSignedIn(true);
            }

            return Task.FromResult(SignInSucceeds);
        }

        public Task<bool> SubmitAsync(LeaderboardTarget target, long score, CancellationToken ct)
        {
            Submitted.Add((target, score));
            if (SubmitThrows != null)
            {
                throw SubmitThrows;
            }

            if (HoldSubmits)
            {
                var pending = new TaskCompletionSource<bool>();
                PendingSubmits.Enqueue(pending);
                return pending.Task;
            }

            return Task.FromResult(SubmitSucceeds);
        }

        public Task<LeaderboardPage> LoadAsync(LeaderboardTarget target, LeaderboardSpan span, int count, CancellationToken ct)
        {
            Loaded.Add(target);
            if (HoldLoads)
            {
                var pending = new TaskCompletionSource<LeaderboardPage>();
                PendingLoads.Enqueue(pending);
                return pending.Task;
            }

            return Task.FromResult(Page(target));
        }
    }

    internal sealed class MemoryUnsentScoreStore : IUnsentScoreStore
    {
        public readonly Dictionary<LeaderboardTarget, long> Kept = new();

        public bool TryLoad(LeaderboardTarget target, out long score)
        {
            return Kept.TryGetValue(target, out score);
        }

        public void Write(LeaderboardTarget target, long score)
        {
            Kept[target] = score;
        }

        public void Clear(LeaderboardTarget target)
        {
            Kept.Remove(target);
        }
    }
}

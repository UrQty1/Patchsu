//Patched for Patchsu
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Logging;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;

namespace osu.Game.LocalProfiles
{
    /// <summary>
    /// Your own plays, through the signed-in account (the same requests the profile page and replay buttons make).
    /// Every request waits for <see cref="BanchoRequestLimiter"/>. Failures return null (and are logged); cancelling the token throws.
    /// </summary>
    internal sealed class AccountBanchoPlaySource
    {
        private readonly IAPIProvider api;

        public AccountBanchoPlaySource(IAPIProvider api)
        {
            this.api = api;
        }

        public Task<APIUser?> GetUser(string name, RulesetInfo ruleset, CancellationToken token)
            => Perform(api, new GetUserRequest(name, ruleset), token);

        public Task<List<SoloScoreInfo>?> GetBestPlays(int userId, RulesetInfo ruleset, int offset, int limit, CancellationToken token)
            => Perform(api, new GetUserScoresRequest(userId, ScoreType.Best, new PaginationParameters(offset, limit), ruleset), token);

        /// <summary>
        /// Downloads the play's replay to a temporary .osr file (importing it deletes the file).
        /// </summary>
        public Task<string?> DownloadReplay(SoloScoreInfo play, CancellationToken token)
            => PerformDownload(api, new DownloadReplayRequest(play), token);

        /// <summary>
        /// Queues the request (after waiting for its turn) and waits for its response: null when it failed.
        /// </summary>
        public static Task<T?> Perform<T>(IAPIProvider api, APIRequest<T> request, CancellationToken token)
            where T : class
        {
            var tcs = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
            request.Success += response => tcs.TrySetResult(response);
            request.Failure += e => fail(request, tcs, e);
            return queue(api, request, tcs, token);
        }

        /// <summary>
        /// Like <see cref="Perform{T}"/>, for a download: the downloaded file, or null.
        /// </summary>
        public static Task<string?> PerformDownload(IAPIProvider api, APIDownloadRequest request, CancellationToken token)
        {
            var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            request.Success += filename => tcs.TrySetResult(filename);
            request.Failure += e => fail(request, tcs, e);
            return queue(api, request, tcs, token);
        }

        private static void fail<T>(APIRequest request, TaskCompletionSource<T?> tcs, Exception e)
            where T : class
        {
            if (e is OperationCanceledException)
                tcs.TrySetCanceled();
            else
            {
                Logger.Log($@"Patchsu: {request.GetType().Name} failed: {e.Message}");
                tcs.TrySetResult(null);
            }
        }

        private static async Task<T?> queue<T>(IAPIProvider api, APIRequest request, TaskCompletionSource<T?> tcs, CancellationToken token)
            where T : class
        {
            await BanchoRequestLimiter.WaitAsync(token).ConfigureAwait(false);

            await using (token.Register(request.Cancel))
            {
                api.Queue(request);
                var result = await tcs.Task.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return result;
            }
        }
    }
}

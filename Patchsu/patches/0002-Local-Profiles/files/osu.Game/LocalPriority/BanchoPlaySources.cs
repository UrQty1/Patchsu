//Patched for Patchsu
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Framework.Logging;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;

namespace osu.Game.LocalPriority
{
    /// <summary>
    /// Where "Fetch top plays" gets a player and their plays and replays from. Every request waits for <see cref="BanchoRequestLimiter"/>.
    /// Failures return null (and are logged); cancelling the token throws.
    /// </summary>
    internal interface IBanchoPlaySource
    {
        Task<APIUser?> GetUser(string name, RulesetInfo ruleset, CancellationToken token);

        Task<List<SoloScoreInfo>?> GetBestPlays(int userId, RulesetInfo ruleset, int offset, int limit, CancellationToken token);

        /// <summary>
        /// Downloads the play's replay to a temporary .osr file (importing it deletes the file).
        /// </summary>
        Task<string?> DownloadReplay(SoloScoreInfo play, CancellationToken token);
    }

    /// <summary>
    /// Your own plays, through the signed-in account (the same requests the profile page and replay buttons make).
    /// </summary>
    internal sealed class AccountBanchoPlaySource : IBanchoPlaySource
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

    /// <summary>
    /// osu! didn't accept the API key (client ID / secret).
    /// </summary>
    internal sealed class BanchoApiKeyRejectedException : Exception
    {
        public BanchoApiKeyRejectedException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Any player's plays, through the user's own osu! API v2 key (an OAuth application of theirs, client credentials, "public" scope),
    /// not lazer's client or the signed-in account.
    /// </summary>
    internal sealed class ApiKeyBanchoPlaySource : IBanchoPlaySource
    {
        private static readonly HttpClient http = createClient();

        private static HttpClient createClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(@"Patchsu");
            return client;
        }

        private static readonly SemaphoreSlim tokenLock = new SemaphoreSlim(1, 1);

        /// <summary>
        /// The last token, reused until shortly before it expires (for the same key only).
        /// </summary>
        private static (string Key, string Token, DateTimeOffset Expires)? cachedToken;

        private readonly string apiUrl;
        private readonly int apiVersion;
        private readonly string clientId;
        private readonly string clientSecret;

        public ApiKeyBanchoPlaySource(string apiUrl, int apiVersion, string clientId, string clientSecret)
        {
            this.apiUrl = apiUrl.TrimEnd('/');
            this.apiVersion = apiVersion;
            this.clientId = clientId.Trim();
            this.clientSecret = clientSecret.Trim();
        }

        public Task<APIUser?> GetUser(string name, RulesetInfo ruleset, CancellationToken token)
            => getJson<APIUser>($@"users/{Uri.EscapeDataString(name)}/{ruleset.ShortName}?key=username", token);

        public Task<List<SoloScoreInfo>?> GetBestPlays(int userId, RulesetInfo ruleset, int offset, int limit, CancellationToken token)
            => getJson<List<SoloScoreInfo>>(string.Create(CultureInfo.InvariantCulture,
                $@"users/{userId}/scores/best?mode={ruleset.ShortName}&limit={limit}&offset={offset}"), token);

        public async Task<string?> DownloadReplay(SoloScoreInfo play, CancellationToken token)
        {
            using var response = await send($@"scores/{play.OnlineID}/download", token).ConfigureAwait(false);

            if (response == null)
                return null;

            string path = Path.Combine(Path.GetTempPath(), $@"patchsu-replay-{play.OnlineID}-{Guid.NewGuid():N}.osr");

            var file = File.Create(path);

            await using (file.ConfigureAwait(false))
                await response.Content.CopyToAsync(file, token).ConfigureAwait(false);

            return path;
        }

        private async Task<T?> getJson<T>(string target, CancellationToken token)
            where T : class
        {
            using var response = await send(target, token).ConfigureAwait(false);

            if (response == null)
                return null;

            string json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            return JsonConvert.DeserializeObject<T>(json);
        }

        /// <summary>
        /// A successful response, or null (logged). A rejected token is renewed once.
        /// </summary>
        private async Task<HttpResponseMessage?> send(string target, CancellationToken token)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                string accessToken = await getToken(token).ConfigureAwait(false);

                await BanchoRequestLimiter.WaitAsync(token).ConfigureAwait(false);

                var request = new HttpRequestMessage(HttpMethod.Get, $@"{apiUrl}/api/v2/{target}");
                request.Headers.Authorization = new AuthenticationHeaderValue(@"Bearer", accessToken);
                request.Headers.Add(@"x-api-version", apiVersion.ToString(CultureInfo.InvariantCulture));

                var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);

                if (response.IsSuccessStatusCode)
                    return response;

                response.Dispose();

                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
                {
                    ForgetToken();
                    continue;
                }

                Logger.Log($@"Patchsu: osu! API request {target.Split('?')[0]} failed: {(int)response.StatusCode} {response.ReasonPhrase}");
                return null;
            }

            return null;
        }

        private string cacheKey => clientId + "\n" + clientSecret;

        /// <summary>
        /// Drops the cached token (also used by tests).
        /// </summary>
        internal static void ForgetToken()
        {
            tokenLock.Wait();
            cachedToken = null;
            tokenLock.Release();
        }

        private async Task<string> getToken(CancellationToken token)
        {
            await tokenLock.WaitAsync(token).ConfigureAwait(false);

            try
            {
                if (cachedToken is var (key, accessToken, expires) && key == cacheKey && expires > DateTimeOffset.UtcNow)
                    return accessToken;

                await BanchoRequestLimiter.WaitAsync(token).ConfigureAwait(false);

                using var content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    [@"client_id"] = clientId,
                    [@"client_secret"] = clientSecret,
                    [@"grant_type"] = @"client_credentials",
                    [@"scope"] = @"public",
                });

                using var response = await http.PostAsync($@"{apiUrl}/oauth/token", content, token).ConfigureAwait(false);

                if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
                    throw new BanchoApiKeyRejectedException(@"osu! didn't accept your API key. Check the client ID and secret in Settings → Patchsu → Patch 2.");

                response.EnsureSuccessStatusCode();

                var result = JsonConvert.DeserializeObject<TokenResponse>(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));

                if (string.IsNullOrEmpty(result?.AccessToken))
                    throw new BanchoApiKeyRejectedException(@"osu! didn't give a token for your API key.");

                // Renewed a minute early, so a token never runs out in the middle of a fetch.
                cachedToken = (cacheKey, result.AccessToken, DateTimeOffset.UtcNow.AddSeconds(Math.Max(0, result.ExpiresIn - 60)));
                return result.AccessToken;
            }
            finally
            {
                tokenLock.Release();
            }
        }

        private class TokenResponse
        {
            [JsonProperty(@"access_token")]
            public string? AccessToken { get; set; }

            [JsonProperty(@"expires_in")]
            public long ExpiresIn { get; set; }
        }
    }
}

//Patched for Patchsu
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using Realms;

namespace osu.Game.LocalPriority
{
    /// <summary>
    /// "Fetch top plays from osu!": the best plays of the osu! player with the profile's name are added to the profile. Beatmaps they
    /// need are downloaded (after asking); each play is added once its beatmap is imported. Then the replays osu! has are downloaded
    /// and take their plays' places. Everything runs under one notification.
    /// </summary>
    public partial class LocalProfileManager
    {
        /// <summary>
        /// How many best plays osu! lists per player and mode (two pages of 100).
        /// </summary>
        public const int BANCHO_TOP_PLAYS = 200;

        private const int bancho_page_size = 100;

        [Resolved]
        private RulesetStore rulesetStore { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private OsuConfigManager? osuConfig { get; set; }

        /// <summary>
        /// Looked up when needed: the dialog overlay is made by the game after this manager is loaded.
        /// </summary>
        private IDialogOverlay? dialogOverlay => game?.Dependencies.Get<IDialogOverlay>();

        /// <summary>
        /// A fetch or its beatmap downloads are running (only one at a time).
        /// </summary>
        private volatile bool banchoImportRunning;

        /// <summary>
        /// The user's own osu! API key (an OAuth application's client ID and secret), for other players' plays.
        /// Settings → Patchsu → Patch 2, kept in the "LocalProfiles" section of PatchsuSettings.json.
        /// </summary>
        public Bindable<string> BanchoApiClientId { get; } = PatchsuSettings.Current.GetBindable(@"LocalProfiles", @"ApiClientId", string.Empty);

        /// <inheritdoc cref="BanchoApiClientId"/>
        public Bindable<string> BanchoApiClientSecret { get; } = PatchsuSettings.Current.GetBindable(@"LocalProfiles", @"ApiClientSecret", string.Empty);

        /// <summary>
        /// After a confirmed fetch ends (its beatmap and replay downloads included), the next one waits this long.
        /// </summary>
        public const int BANCHO_FETCH_COOLDOWN_MINUTES = 10;

        /// <summary>
        /// When the last confirmed fetch ended (UTC, round-trip format), so the wait survives restarts.
        /// </summary>
        private readonly Bindable<string> lastBanchoFetchEnded = PatchsuSettings.Current.GetBindable(@"LocalProfiles", @"TopPlaysFetchEndedAt", string.Empty);

        /// <summary>
        /// The player was found and the user confirmed the fetch: its end starts the wait.
        /// </summary>
        private volatile bool banchoFetchConfirmed;

        /// <summary>
        /// How long until top plays can be fetched again (zero when they can). Never more than the full wait, even if the clock went back.
        /// </summary>
        public TimeSpan BanchoFetchCooldownLeft
        {
            get
            {
                if (!DateTimeOffset.TryParse(lastBanchoFetchEnded.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var ended))
                    return TimeSpan.Zero;

                var cooldown = TimeSpan.FromMinutes(BANCHO_FETCH_COOLDOWN_MINUTES);
                var left = ended + cooldown - DateTimeOffset.UtcNow;
                return left <= TimeSpan.Zero ? TimeSpan.Zero : left > cooldown ? cooldown : left;
            }
        }

        private readonly BindableBool banchoFetchCoolingDown = new BindableBool();

        /// <summary>
        /// True while <see cref="BanchoFetchCooldownLeft"/> isn't zero (the fetch button looks unclickable). Changes on the update thread.
        /// </summary>
        public IBindable<bool> BanchoFetchCoolingDown => banchoFetchCoolingDown;

        private ScheduledDelegate? banchoFetchCooldownEnd;

        /// <summary>
        /// Called from <see cref="LoadComplete"/>: follows the saved end time (written from the fetch's thread) on the update thread.
        /// </summary>
        private void trackBanchoFetchCooldown() =>
            lastBanchoFetchEnded.BindValueChanged(_ => Scheduler.AddOnce(updateBanchoFetchCooldown), true);

        private void updateBanchoFetchCooldown()
        {
            banchoFetchCooldownEnd?.Cancel();

            var left = BanchoFetchCooldownLeft;
            banchoFetchCoolingDown.Value = left > TimeSpan.Zero;

            if (left > TimeSpan.Zero)
                banchoFetchCooldownEnd = Scheduler.AddDelayed(updateBanchoFetchCooldown, left.TotalMilliseconds + 50);
        }

        /// <summary>
        /// Tests: lets the next fetch start right away.
        /// </summary>
        internal void ResetBanchoFetchCooldown() => lastBanchoFetchEnded.Value = string.Empty;

        public bool HasBanchoApiKey => !string.IsNullOrWhiteSpace(BanchoApiClientId.Value) && !string.IsNullOrWhiteSpace(BanchoApiClientSecret.Value);

        /// <summary>
        /// Tests: used instead of the real osu! API when the API key is used.
        /// </summary>
        internal IBanchoPlaySource? ApiKeySourceOverride { get; set; }

        /// <summary>
        /// The signed-in online account (kept apart while a local profile is the player), or null.
        /// </summary>
        private APIUser? signedInAccount
        {
            get
            {
                if (api.State.Value != APIState.Online)
                    return null;

                var account = IsLocalProfileActive ? LocalPriorityPolicy.OnlineAccountUser : api.LocalUser.Value;
                return account != null && account.Id > 1 && !LocalPriorityPolicy.IsOfflineProfileUser(account) ? account : null;
            }
        }

        /// <summary>
        /// osu! treats spaces and underscores in usernames the same, and ignores case.
        /// </summary>
        private static bool sameOsuUsername(string a, string b) =>
            string.Equals(a.Trim().Replace(' ', '_'), b.Trim().Replace(' ', '_'), StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Where the profile's plays come from: the signed-in account if it is the player named like the profile, else the user's own
        /// API key (never the account for somebody else's plays), or null with the reason when neither can be used.
        /// </summary>
        private IBanchoPlaySource? pickBanchoSource(LocalProfile profile, out string? reason)
        {
            reason = null;
            var account = signedInAccount;

            if (account != null && sameOsuUsername(account.Username, profile.Name))
                return new AccountBanchoPlaySource(api);

            if (HasBanchoApiKey)
                return ApiKeySourceOverride ?? new ApiKeyBanchoPlaySource(api.Endpoints.APIUrl, api.APIVersion, BanchoApiClientId.Value, BanchoApiClientSecret.Value);

            if (account != null)
            {
                reason = $@"""{profile.Name}"" isn't your signed-in osu! account ({account.Username}). To fetch another player's plays, "
                         + @"add your own osu! API key in Settings → Patchsu → Patch 2.";
            }
            else
            {
                reason = IsLocalProfileActive && !LocalProfilesUseOnlineAccount.Value
                    ? @"Fetching top plays needs your online account (sign in to it and turn on ""Use your online account for beatmap and leaderboard requests"" in Settings → Patchsu → Patch 2) or your own osu! API key (same place)."
                    : @"Fetching top plays needs your online account or your own osu! API key (Settings → Patchsu → Patch 2). Sign in first.";
            }

            return null;
        }

        /// <summary>
        /// Asks osu! for the best plays (in the current mode) of the player named like the profile and adds them to the profile.
        /// Your own plays go through the signed-in account (while a local profile is active, with "Use your online account…" on);
        /// anybody else's need your own API key (<see cref="pickBanchoSource"/>). Beatmaps are downloaded with the signed-in account only.
        /// </summary>
        public void FetchBanchoTopPlays(Guid profileId)
        {
            var profile = Store.GetProfile(profileId);
            var ruleset = gameRuleset.Value;

            if (profile == null || ruleset == null)
                return;

            if (banchoImportRunning)
            {
                postBanchoMessage(@"Top plays are already being fetched. Wait for it to finish (or cancel it in the notifications).");
                return;
            }

            var cooldownLeft = BanchoFetchCooldownLeft;

            if (cooldownLeft > TimeSpan.Zero)
            {
                postBanchoMessage($@"Top plays can be fetched once every {BANCHO_FETCH_COOLDOWN_MINUTES} minutes, counted from when the last fetch finished. "
                                  + $@"Try again in {formatCooldown(cooldownLeft)}.");
                return;
            }

            var source = pickBanchoSource(profile, out string? reason);

            if (source == null)
            {
                postBanchoMessage(reason!);
                return;
            }

            banchoImportRunning = true;
            banchoFetchConfirmed = false;

            var notification = new BanchoFetchNotification
            {
                Text = $@"Looking for ""{profile.Name}"" on osu! ({ruleset.Name})...",
                State = ProgressNotificationState.Active,
            };

            var cancellation = new CancellationTokenSource();

            notification.CancelRequested += () =>
            {
                cancellation.Cancel();
                return true;
            };

            PostNotification?.Invoke(notification);

            Task.Run(async () =>
            {
                try
                {
                    var plays = await fetchBanchoTopPlays(source, profile, ruleset, notification, cancellation.Token).ConfigureAwait(false);

                    if (plays == null)
                        return;

                    var tcs = new TaskCompletionSource<bool>();
                    Schedule(() => prepareBanchoImport(source, profile, ruleset, plays, notification, cancellation, tcs));
                    await tcs.Task.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    notification.State = ProgressNotificationState.Cancelled;
                }
                catch (BanchoApiKeyRejectedException e)
                {
                    notification.Text = e.Message;
                    notification.State = ProgressNotificationState.Cancelled;
                }
                catch (Exception e)
                {
                    Logger.Error(e, $@"Patchsu: could not fetch the top plays of ""{profile.Name}"".");
                    notification.Text = @"Could not fetch the top plays. Check logs for more information.";
                    notification.State = ProgressNotificationState.Cancelled;
                }
                finally
                {
                    // A confirmed fetch starts the wait when it ends, downloads included (also when it was cancelled or failed).
                    if (banchoFetchConfirmed)
                        lastBanchoFetchEnded.Value = DateTimeOffset.UtcNow.ToString(@"o", CultureInfo.InvariantCulture);

                    banchoImportRunning = false;
                }
            });
        }

        /// <summary>
        /// "7 minutes 5 seconds", "1 minute", "40 seconds" (whole seconds, rounded up).
        /// </summary>
        private static string formatCooldown(TimeSpan left)
        {
            int total = Math.Max(1, (int)Math.Ceiling(left.TotalSeconds));
            int minutes = total / 60;
            int seconds = total % 60;

            static string unit(int n, string name) => $@"{n} {name}{(n == 1 ? string.Empty : @"s")}";

            if (minutes == 0)
                return unit(seconds, @"second");

            return seconds == 0 ? unit(minutes, @"minute") : $@"{unit(minutes, @"minute")} {unit(seconds, @"second")}";
        }

        private void postBanchoMessage(string text) => PostNotification?.Invoke(new SimpleNotification
        {
            Text = text,
            Icon = FontAwesome.Solid.Trophy,
        });

        /// <summary>
        /// The player's best plays in the mode, or null (with the notification closed / telling why) if there are none.
        /// </summary>
        private async Task<List<SoloScoreInfo>?> fetchBanchoTopPlays(IBanchoPlaySource source, LocalProfile profile, RulesetInfo ruleset, ProgressNotification notification,
                                                                     CancellationToken token)
        {
            string name = profile.Name;
            var user = await source.GetUser(name, ruleset, token).ConfigureAwait(false);

            if (user == null || user.Id <= 1)
            {
                notification.Text = $@"There is no osu! player named ""{name}"".";
                notification.State = ProgressNotificationState.Cancelled;
                return null;
            }

            notification.Text = $@"Found {user.Username} on osu!. Confirm the fetch...";

            if (!await confirmBanchoFetch(source, user, profile, ruleset, token).ConfigureAwait(false))
            {
                notification.Text = $@"Top plays of {user.Username} not fetched.";
                notification.State = ProgressNotificationState.Cancelled;
                return null;
            }

            banchoFetchConfirmed = true;
            notification.Text = $@"Fetching the top plays of {user.Username} ({ruleset.Name})...";

            var plays = new List<SoloScoreInfo>();

            for (int offset = 0; offset < BANCHO_TOP_PLAYS; offset += bancho_page_size)
            {
                var page = await source.GetBestPlays(user.Id, ruleset, offset, bancho_page_size, token).ConfigureAwait(false);

                if (page == null || page.Count == 0)
                    break;

                plays.AddRange(page);
                notification.Progress = (float)plays.Count / BANCHO_TOP_PLAYS;

                if (page.Count < bancho_page_size)
                    break;
            }

            // Plays without their beatmap's details can't be matched to a beatmap.
            plays.RemoveAll(p => p.Beatmap == null || p.RulesetID != ruleset.OnlineID);

            if (plays.Count == 0)
            {
                notification.Text = $@"{user.Username} has no top plays in {ruleset.Name}.";
                notification.State = ProgressNotificationState.Cancelled;
                return null;
            }

            return plays;
        }

        /// <summary>
        /// Asks whether to go on now that the player is found (nothing else is sent before). Dismissing the dialog says no.
        /// </summary>
        private async Task<bool> confirmBanchoFetch(IBanchoPlaySource source, APIUser user, LocalProfile profile, RulesetInfo ruleset, CancellationToken token)
        {
            var dialogs = dialogOverlay;

            if (dialogs == null)
                return true;

            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            string via = source is AccountBanchoPlaySource ? @"your signed-in account" : @"your osu! API key";

            Schedule(() => dialogs.Push(new BanchoConfirmDialog(user.Username, profile.Name, ruleset.Name, via,
                () => answer.TrySetResult(true), () => answer.TrySetResult(false))));

            await using (token.Register(() => answer.TrySetCanceled()))
                return await answer.Task.ConfigureAwait(false);
        }

        /// <summary>
        /// Adds the plays whose beatmaps are imported, then asks whether to download the others' beatmaps. Runs on the update thread.
        /// </summary>
        private void prepareBanchoImport(IBanchoPlaySource source, LocalProfile profile, RulesetInfo ruleset, List<SoloScoreInfo> plays, ProgressNotification notification,
                                         CancellationTokenSource cancellation, TaskCompletionSource<bool> done)
        {
            var run = new BanchoImportRun(source, profile, ruleset, plays, cancellation.Token, done);
            var found = findBanchoBeatmaps(plays);

            var ready = plays.Where(p => found.ContainsKey(p)).ToList();
            addBanchoScores(run, ready, found);

            var missing = plays.Where(p => !found.ContainsKey(p)).ToList();

            // Without its set's details a beatmap can't be downloaded.
            run.Unavailable += missing.RemoveAll(p => p.Beatmap!.BeatmapSet == null);

            // One download per beatmap set; the set's details come with each play (the first play of a set is enough).
            var sets = missing.GroupBy(p => p.Beatmap!.BeatmapSet!.OnlineID)
                              .Select(g => g.First().Beatmap!.BeatmapSet!)
                              .ToList();

            if (sets.Count == 0 || beatmapManager == null)
            {
                run.Unavailable += missing.Count;
                finishBanchoImport(run, notification);
                return;
            }

            // Beatmaps are only downloaded with the signed-in account (like osu!'s own downloads), never with the API key.
            if (signedInAccount == null)
            {
                run.NoAccount += missing.Count;
                finishBanchoImport(run, notification);
                return;
            }

            notification.Text = $@"{missing.Count:N0} top plays of {profile.Name} are on beatmaps you don't have.";

            void download() => Task.Run(async () =>
            {
                try
                {
                    await downloadBanchoBeatmaps(run, sets, missing, notification, cancellation.Token).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    done.TrySetException(e);
                }
            });

            void skip()
            {
                run.Skipped += missing.Count;
                finishBanchoImport(run, notification);
            }

            var dialogs = dialogOverlay;

            if (dialogs == null)
            {
                download();
                return;
            }

            dialogs.Push(new BanchoDownloadDialog(profile.Name, ready.Count, missing.Count, sets.Count, download, skip));
        }

        /// <summary>
        /// How many beatmap sets are downloaded at once.
        /// </summary>
        private const int bancho_parallel_downloads = 2;

        /// <summary>
        /// Downloads and imports the beatmap sets (a couple at a time) under the fetch's one notification, which counts how many are
        /// downloaded and how many are left. Imports are quiet (no notification per beatmap); each set's plays are added as soon as it's imported.
        /// </summary>
        private async Task downloadBanchoBeatmaps(BanchoImportRun run, List<APIBeatmapSet> sets, List<SoloScoreInfo> missing, ProgressNotification notification,
                                                  CancellationToken token)
        {
            bool noVideo = osuConfig?.Get<bool>(OsuSetting.PreferNoVideo) ?? true;
            var playsBySet = missing.GroupBy(p => p.Beatmap!.BeatmapSet!.OnlineID).ToDictionary(g => g.Key, g => g.ToList());
            var progress = new float[sets.Count];
            int downloaded = 0;
            int failed = 0;
            int handled = 0;

            void updateNotification()
            {
                int done = Volatile.Read(ref downloaded);
                int bad = Volatile.Read(ref failed);
                int left = sets.Count - done - bad;

                notification.Text = $@"Downloading beatmaps for the top plays of {run.Profile.Name}: {done:N0} downloaded, {left:N0} left"
                                    + (bad > 0 ? $@" ({bad:N0} failed)" : string.Empty);
                notification.Progress = progress.Sum() / sets.Count;
            }

            updateNotification();

            await runBanchoWorkers(sets, token, async (set, index) =>
            {
                var plays = playsBySet[set.OnlineID];
                bool imported = false;

                try
                {
                    imported = await downloadBanchoBeatmapSet(set, noVideo, p =>
                    {
                        progress[index] = p;
                        updateNotification();
                    }, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Logger.Error(e, $@"Patchsu: importing beatmap set {set.OnlineID} failed.");
                }

                progress[index] = 1;
                Interlocked.Increment(ref imported ? ref downloaded : ref failed);
                Interlocked.Add(ref handled, plays.Count);
                updateNotification();

                // Counted and added on the update thread (the run's counters are only changed there).
                var added = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

                Schedule(() =>
                {
                    if (!imported)
                    {
                        run.Unavailable += plays.Count;
                        added.TrySetResult(true);
                        return;
                    }

                    var found = findBanchoBeatmaps(plays);
                    addBanchoScores(run, plays.Where(found.ContainsKey).ToList(), found);
                    // A beatmap changed since the play was set (or left out of the download) has nothing to attach the play to.
                    run.Unavailable += plays.Count(p => !found.ContainsKey(p));
                    added.TrySetResult(true);
                });

                await added.Task.ConfigureAwait(false);
            }).ConfigureAwait(false);

            // Cancelled: the plays whose beatmaps weren't downloaded are skipped.
            int skipped = missing.Count - Volatile.Read(ref handled);

            var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            Schedule(() =>
            {
                run.Skipped += skipped;
                finishBanchoImport(run, notification);
                finished.TrySetResult(true);
            });

            await finished.Task.ConfigureAwait(false);
        }

        /// <summary>
        /// Downloads one beatmap set and imports it without a notification of its own. True once imported, false if the download failed.
        /// A set that already is imported isn't downloaded again.
        /// </summary>
        private async Task<bool> downloadBanchoBeatmapSet(APIBeatmapSet set, bool noVideo, Action<float> progressed, CancellationToken token)
        {
            int id = set.OnlineID;

            if (realm.Run(r => r.All<BeatmapSetInfo>().Any(s => s.OnlineID == id && !s.DeletePending)))
                return true;

            var request = new DownloadBeatmapSetRequest(set, noVideo);
            request.DownloadProgressed += progressed;

            string? file = await AccountBanchoPlaySource.PerformDownload(api, request, token).ConfigureAwait(false);

            if (file == null)
                return false;

            // Imports and deletes the downloaded file, quietly (the per-beatmap import notification is what the downloader would show).
            return await beatmapManager!.Import(new Database.ImportTask(file), cancellationToken: token).ConfigureAwait(false) != null;
        }

        /// <summary>
        /// The imported beatmap each play is on: the same version (MD5), else the same beatmap ID (an updated version), never one pending deletion.
        /// One query for all of them.
        /// </summary>
        private Dictionary<SoloScoreInfo, Guid> findBanchoBeatmaps(IReadOnlyList<SoloScoreInfo> plays)
        {
            var result = new Dictionary<SoloScoreInfo, Guid>();

            if (plays.Count == 0 || beatmapManager == null)
                return result;

            var hashes = plays.Select(p => p.Beatmap!.Checksum).Where(h => !string.IsNullOrEmpty(h)).Distinct().ToArray();
            var ids = plays.Select(p => p.BeatmapID).Where(id => id > 0).Distinct().ToArray();

            var conditions = hashes.Select((_, i) => $@"{nameof(BeatmapInfo.MD5Hash)} == ${i}")
                                   .Concat(ids.Select((_, i) => $@"{nameof(BeatmapInfo.OnlineID)} == ${hashes.Length + i}"))
                                   .ToArray();

            if (conditions.Length == 0)
                return result;

            var arguments = hashes.Select(h => (Realms.QueryArgument)h).Concat(ids.Select(id => (Realms.QueryArgument)id)).ToArray();

            realm.Run(r =>
            {
                // A beatmap just imported on another thread may not be visible to the update thread's realm until its next refresh.
                r.Refresh();

                var byHash = new Dictionary<string, Guid>();
                var byId = new Dictionary<int, Guid>();

                foreach (var b in r.All<BeatmapInfo>().Filter(string.Join(@" OR ", conditions), arguments))
                {
                    if (b.BeatmapSet == null || b.BeatmapSet.DeletePending)
                        continue;

                    byHash.TryAdd(b.MD5Hash, b.ID);

                    if (b.OnlineID > 0)
                        byId.TryAdd(b.OnlineID, b.ID);
                }

                foreach (var play in plays)
                {
                    if (byHash.TryGetValue(play.Beatmap!.Checksum, out var id) || byId.TryGetValue(play.BeatmapID, out id))
                        result[play] = id;
                }
            });

            return result;
        }

        /// <summary>
        /// Adds the plays to the profile as scores without replays. Plays already there (same beatmap, set within 2 s) are left out.
        /// </summary>
        private void addBanchoScores(BanchoImportRun run, IReadOnlyList<SoloScoreInfo> plays, IReadOnlyDictionary<SoloScoreInfo, Guid> beatmaps)
        {
            if (plays.Count == 0)
                return;

            var rulesetInstance = run.RulesetInstance ??= run.Ruleset.CreateInstance();
            var profile = run.Profile;
            var added = new List<Guid>();

            realm.Write(r =>
            {
                var ruleset = r.Find<RulesetInfo>(run.Ruleset.ShortName);

                if (ruleset == null)
                    return;

                // The profile's plays on these beatmaps, read once (only the beatmap and date are needed).
                var beatmapIds = new HashSet<Guid>();
                foreach (var p in plays)
                {
                    if (beatmaps.TryGetValue(p, out var id))
                        beatmapIds.Add(id);
                }

                var existing = new Dictionary<(Guid, long), Guid>();
                // Plays whose replay was imported keep osu!'s score IDs (their replay's date can differ from the API's).
                var byOnlineId = new Dictionary<long, Guid>();
                var byLegacyId = new Dictionary<long, Guid>();

                var own = r.All<ScoreInfo>()
                           .Filter($@"{nameof(ScoreInfo.User)}.{nameof(Models.RealmUser.OnlineID)} == $0 AND {nameof(ScoreInfo.DeletePending)} == false", profile.UserId);

                foreach (var s in own)
                {
                    if (s.BeatmapInfo == null || !beatmapIds.Contains(s.BeatmapInfo.ID))
                        continue;

                    existing.TryAdd((s.BeatmapInfo.ID, s.Date.ToUnixTimeSeconds()), s.ID);

                    if (s.OnlineID > 0)
                        byOnlineId.TryAdd(s.OnlineID, s.ID);

                    if (s.LegacyOnlineID > 0)
                        byLegacyId.TryAdd(s.LegacyOnlineID, s.ID);
                }

                foreach (var play in plays)
                {
                    if (!beatmaps.TryGetValue(play, out var beatmapId))
                        continue;

                    long seconds = play.EndedAt.ToUnixTimeSeconds();

                    Guid found = default;
                    bool matched = (play.OnlineID > 0 && byOnlineId.TryGetValue(play.OnlineID, out found))
                                   || (play.LegacyScoreId is ulong legacyId && byLegacyId.TryGetValue((long)legacyId, out found));

                    if (!matched)
                    {
                        for (int d = -2; d <= 2; d++)
                        {
                            if (existing.TryGetValue((beatmapId, seconds + d), out found))
                            {
                                matched = true;
                                break;
                            }
                        }
                    }

                    if (matched)
                    {
                        run.Scores[play] = found;
                        run.AlreadyThere++;
                        continue;
                    }

                    var beatmap = r.Find<BeatmapInfo>(beatmapId);

                    if (beatmap == null)
                    {
                        run.Unavailable++;
                        continue;
                    }

                    var score = play.ToScoreInfo(play.Mods.Select(m => m.ToMod(rulesetInstance)).ToArray(), beatmap);

                    // Only on this profile: no online ID (the results screen would offer to watch a replay that isn't there) and no online replay.
                    score.OnlineID = -1;
                    score.LegacyOnlineID = -1;
                    score.HasOnlineReplay = false;
                    // osu!'s PP comes from its own (often older) calculation: calculated here like every other local score.
                    score.PP = null;
                    score.Ruleset = ruleset;
                    // The score only links to its beatmap while this matches the beatmap's file hash (PP, leaderboards, the profile).
                    score.BeatmapHash = beatmap.Hash;
                    score.User = profile.ToUser();
                    score.Passed = true;
                    score.StatisticsJson = JsonConvert.SerializeObject(score.Statistics);
                    score.MaximumStatisticsJson = JsonConvert.SerializeObject(score.MaximumStatistics);

                    r.Add(score);
                    existing[(beatmapId, seconds)] = score.ID;
                    run.Scores[play] = score.ID;
                    run.Added++;
                    added.Add(score.ID);
                }
            });

            // Never recorded as attempts: each counts as one play from its score (play count, hits, play time), like synced plays.
            Store.UpdateBanchoScores(profile.Id, added);
            refreshScoreDisplays();
        }

        /// <summary>
        /// Plays fetched by an earlier version were saved without <see cref="ScoreInfo.BeatmapHash"/>, so they had no beatmap (no PP,
        /// not on the profile). Gives local profiles' scores missing it their beatmap's hash. Called once the manager is loaded.
        /// </summary>
        private void repairScoresWithoutBeatmapHash()
        {
            var profileUserIds = Store.GetProfiles().Select(p => p.UserId).ToHashSet();

            bool any = realm.Run(r => r.All<ScoreInfo>().Filter($@"{nameof(ScoreInfo.BeatmapHash)} == ''").AsEnumerable()
                                       .Any(s => s.BeatmapInfo != null && profileUserIds.Contains(s.RealmUser.OnlineID)));

            if (!any)
                return;

            int repaired = 0;

            realm.Write(r =>
            {
                foreach (var s in r.All<ScoreInfo>().Filter($@"{nameof(ScoreInfo.BeatmapHash)} == ''").ToList())
                {
                    if (s.BeatmapInfo == null || !profileUserIds.Contains(s.RealmUser.OnlineID))
                        continue;

                    s.BeatmapHash = s.BeatmapInfo.Hash;
                    repaired++;
                }
            });

            Logger.Log($@"Patchsu: gave {repaired} local profile score(s) their beatmap's hash.");
            refreshScoreDisplays();
        }

        /// <summary>
        /// Plays fetched by earlier versions without a replay counted no play, hits or play time (only the ones whose replay was
        /// downloaded did, as synced plays). Marks them once, like newly fetched ones. They are the local profiles' scores that
        /// have no replay file and no online ID: plays set here always save a replay. Called once the manager is loaded.
        /// </summary>
        private void migrateBanchoScores()
        {
            if (!Store.TakeMigration(2))
                return;

            var profiles = Store.GetProfiles();
            var byUserId = profiles.ToDictionary(p => p.UserId, p => p.Id);
            var found = new Dictionary<Guid, List<Guid>>();

            realm.Run(r =>
            {
                foreach (var s in r.All<ScoreInfo>().Filter($@"{nameof(ScoreInfo.DeletePending)} == false AND {nameof(ScoreInfo.OnlineID)} <= 0 AND {nameof(ScoreInfo.Files)}.@count == 0"))
                {
                    if (!byUserId.TryGetValue(s.RealmUser.OnlineID, out var profileId))
                        continue;

                    if (!found.TryGetValue(profileId, out var list))
                        found[profileId] = list = new List<Guid>();

                    list.Add(s.ID);
                }
            });

            foreach (var profile in profiles)
            {
                if (!found.TryGetValue(profile.Id, out var ids))
                    continue;

                var synced = profile.SyncedScores.Select(s => s.ScoreId).ToHashSet();
                ids.RemoveAll(synced.Contains);

                if (ids.Count == 0)
                    continue;

                Store.UpdateBanchoScores(profile.Id, ids);
                Logger.Log($@"Patchsu: {ids.Count} play(s) fetched from osu! now count towards ""{profile.Name}""'s play count and play time.");
            }
        }

        /// <summary>
        /// Plays fetched by earlier versions without a replay kept osu!'s PP, so sorting leaderboards by PP mixed it with the PP
        /// calculated here. Clears it once (same plays as <see cref="migrateBanchoScores"/>). Called once the manager is loaded.
        /// </summary>
        private void clearBanchoScoresPP()
        {
            if (!Store.TakeMigration(3))
                return;

            var profileUserIds = Store.GetProfiles().Select(p => p.UserId).ToHashSet();
            int cleared = 0;

            realm.Write(r =>
            {
                foreach (var s in r.All<ScoreInfo>().Filter($@"{nameof(ScoreInfo.PP)} != nil AND {nameof(ScoreInfo.OnlineID)} <= 0 AND {nameof(ScoreInfo.Files)}.@count == 0").ToList())
                {
                    if (!profileUserIds.Contains(s.RealmUser.OnlineID))
                        continue;

                    s.PP = null;
                    cleared++;
                }
            });

            if (cleared > 0)
                Logger.Log($@"Patchsu: cleared osu!'s PP from {cleared} play(s) fetched from osu!.");
        }

        /// <summary>
        /// The plays are in: downloads the replays osu! has for them (plays without one so far only), then completes. Update thread.
        /// </summary>
        private void finishBanchoImport(BanchoImportRun run, ProgressNotification notification)
        {
            var wanted = run.Scores.Where(kv => kv.Key.HasReplay && kv.Key.OnlineID > 0).ToList();
            var ids = wanted.Select(kv => kv.Value).ToHashSet();
            var withoutReplay = realm.Run(r => ids.Where(id => r.Find<ScoreInfo>(id) is ScoreInfo s && s.Files.Count == 0).ToHashSet());
            var replays = wanted.Where(kv => withoutReplay.Contains(kv.Value)).ToList();

            if (replays.Count == 0 || run.Token.IsCancellationRequested)
            {
                completeBanchoImport(run, notification);
                return;
            }

            Task.Run(async () =>
            {
                try
                {
                    await downloadBanchoReplays(run, replays, notification).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    run.Done.TrySetException(e);
                }
            });
        }

        /// <summary>
        /// Downloads the replays (a couple at a time) and imports them quietly under the fetch's notification. Each imported replay's
        /// score takes its play's place on the profile (the play without a replay is removed).
        /// </summary>
        private async Task downloadBanchoReplays(BanchoImportRun run, List<KeyValuePair<SoloScoreInfo, Guid>> replays, ProgressNotification notification)
        {
            int downloaded = 0;
            int failed = 0;
            var token = run.Token;

            void updateNotification()
            {
                int done = Volatile.Read(ref downloaded);
                int bad = Volatile.Read(ref failed);

                notification.Text = $@"Downloading replays for the top plays of {run.Profile.Name}: {done:N0} downloaded, {replays.Count - done - bad:N0} left"
                                    + (bad > 0 ? $@" ({bad:N0} failed)" : string.Empty);
                notification.Progress = (float)(done + bad) / replays.Count;
            }

            updateNotification();

            await runBanchoWorkers(replays, token, async (item, _) =>
            {
                var (play, placeholderId) = (item.Key, item.Value);
                Guid? importedId = null;

                try
                {
                    importedId = await downloadBanchoReplay(run.Source, play, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    Logger.Error(e, $@"Patchsu: importing the replay of score {play.OnlineID} failed.");
                }

                var attached = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Schedule(() => attached.TrySetResult(importedId is Guid id && attachBanchoReplay(run, placeholderId, id)));

                bool ok = await attached.Task.ConfigureAwait(false);
                Interlocked.Increment(ref ok ? ref downloaded : ref failed);
                updateNotification();
            }).ConfigureAwait(false);

            int added = Volatile.Read(ref downloaded);
            int notDownloaded = replays.Count - added - Volatile.Read(ref failed);

            Schedule(() =>
            {
                run.ReplaysAdded += added;
                run.ReplaysSkipped += notDownloaded;
                completeBanchoImport(run, notification);
            });
        }

        private static Task runBanchoWorkers<T>(IReadOnlyList<T> items, CancellationToken token, Func<T, int, Task> work)
        {
            int next = -1;

            async Task worker()
            {
                int i;

                while ((i = Interlocked.Increment(ref next)) < items.Count && !token.IsCancellationRequested)
                {
                    try
                    {
                        await work(items[i], i).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            }

            return Task.WhenAll(Enumerable.Range(0, Math.Min(bancho_parallel_downloads, items.Count)).Select(_ => Task.Run(worker)));
        }

        /// <summary>
        /// Downloads one replay and imports it without a notification. The imported score's ID, or null.
        /// </summary>
        private async Task<Guid?> downloadBanchoReplay(IBanchoPlaySource source, SoloScoreInfo play, CancellationToken token)
        {
            string? file = await source.DownloadReplay(play, token).ConfigureAwait(false);

            if (file == null)
                return null;

            // A notification that is never posted: the import stays quiet (the fetch's notification counts it).
            var imported = await scoreManager.Import(new ProgressNotification(), new[] { new Database.ImportTask(file) }).ConfigureAwait(false);
            return imported.FirstOrDefault()?.ID;
        }

        /// <summary>
        /// Moves the imported replay's score to the profile (like importing replays does) and removes the play it replaces.
        /// False if the score is on another local profile (it stays there, and so does the play). Update thread.
        /// </summary>
        private bool attachBanchoReplay(BanchoImportRun run, Guid placeholderId, Guid importedId)
        {
            var profile = run.Profile;
            var otherProfiles = Store.GetProfiles().Where(p => p.Id != profile.Id).Select(p => p.UserId).ToHashSet();
            SyncedScore? synced = null;
            bool attached = false;

            realm.Write(r =>
            {
                var imported = r.Find<ScoreInfo>(importedId);
                var placeholder = r.Find<ScoreInfo>(placeholderId);

                if (imported == null || imported.ID == placeholderId || otherProfiles.Contains(imported.RealmUser.OnlineID))
                    return;

                if (imported.RealmUser.OnlineID != profile.UserId)
                {
                    synced = SyncedScore.From(imported);
                    imported.RealmUser = profile.ToRealmUser();
                }

                imported.DeletePending = false;

                if (placeholder != null && placeholder.Files.Count == 0)
                    placeholder.DeletePending = true;

                attached = true;
            });

            // Like imported replays: "unsync" gives it back to the player named in the replay.
            if (synced != null)
                Store.AddSyncedScores(profile.Id, new[] { synced });

            if (attached)
            {
                // The replay's score counts the play now (as a synced play), not the play it replaced.
                Store.UpdateBanchoScores(profile.Id, Array.Empty<Guid>(), new[] { placeholderId });
                refreshScoreDisplays();
            }

            return attached;
        }

        private void completeBanchoImport(BanchoImportRun run, ProgressNotification notification)
        {
            var parts = new List<string> { $@"Added {run.Added:N0} of {run.Total:N0} top plays of {run.Profile.Name} ({run.Ruleset.Name})." };

            if (run.ReplaysAdded > 0)
                parts.Add($@"{run.ReplaysAdded:N0} with their replay.");

            if (run.ReplaysSkipped > 0)
                parts.Add($@"{run.ReplaysSkipped:N0} replays not downloaded (cancelled).");

            if (run.AlreadyThere > 0)
                parts.Add($@"{run.AlreadyThere:N0} were already there.");

            if (run.Skipped > 0)
                parts.Add($@"{run.Skipped:N0} skipped (beatmap not downloaded).");

            if (run.NoAccount > 0)
                parts.Add($@"{run.NoAccount:N0} skipped (sign in to download their beatmaps).");

            if (run.Unavailable > 0)
                parts.Add($@"{run.Unavailable:N0} could not be added (beatmap unavailable or changed since).");

            notification.CompletionText = string.Join(@" ", parts);
            notification.Progress = 1;
            notification.State = ProgressNotificationState.Completed;
            run.Done.TrySetResult(true);
        }

        private class BanchoImportRun
        {
            /// <summary>
            /// Where the plays and their replays come from.
            /// </summary>
            public readonly IBanchoPlaySource Source;

            public readonly LocalProfile Profile;
            public readonly RulesetInfo Ruleset;
            public readonly int Total;

            public Ruleset? RulesetInstance;

            public readonly CancellationToken Token;
            public readonly TaskCompletionSource<bool> Done;

            /// <summary>
            /// Each play's score on the profile (added now or already there).
            /// </summary>
            public readonly Dictionary<SoloScoreInfo, Guid> Scores = new Dictionary<SoloScoreInfo, Guid>();

            public int Added;
            public int AlreadyThere;
            public int Skipped;
            public int NoAccount;
            public int Unavailable;
            public int ReplaysAdded;
            public int ReplaysSkipped;

            public BanchoImportRun(IBanchoPlaySource source, LocalProfile profile, RulesetInfo ruleset, IReadOnlyList<SoloScoreInfo> plays, CancellationToken token,
                                   TaskCompletionSource<bool> done)
            {
                Source = source;
                Profile = profile;
                Ruleset = ruleset;
                Total = plays.Count;
                Token = token;
                Done = done;
            }
        }

        /// <summary>
        /// The fetch's one notification. Unlike other progress notifications it can be swiped away (or clicked, or closed) while
        /// it runs: that only moves it to the notification list, the fetch goes on. Closing it there cancels the fetch.
        /// </summary>
        private partial class BanchoFetchNotification : ProgressNotification
        {
            protected override bool AllowFlingDismiss => true;

            public override void Close(bool runFlingAnimation)
            {
                if ((State == ProgressNotificationState.Active || State == ProgressNotificationState.Queued) && IsInToastTray)
                {
                    ForwardToOverlay?.Invoke();
                    return;
                }

                base.Close(runFlingAnimation);
            }
        }

        /// <summary>
        /// Closing it without a button (Escape, clicking outside) presses the last one: skip.
        /// </summary>
        private partial class BanchoConfirmDialog : PopupDialog
        {
            public BanchoConfirmDialog(string username, string profileName, string rulesetName, string via, Action fetch, Action decline)
            {
                Icon = FontAwesome.Solid.Trophy;
                HeaderText = $@"Fetch the top plays of {username}?";
                BodyText = $@"Adds up to {BANCHO_TOP_PLAYS} best plays ({rulesetName}) for ""{profileName}"" from account with same name, with the replays Bancho has, "
                           + $@"through {via}. You'll be asked before any beatmap is downloaded. "
                           + $@"Once this finishes, top plays can't be fetched again for {BANCHO_FETCH_COOLDOWN_MINUTES} minutes.";

                Buttons = new PopupDialogButton[]
                {
                    new PopupDialogOkButton
                    {
                        Text = @"Yes, fetch them",
                        Action = fetch,
                    },
                    new PopupDialogCancelButton
                    {
                        Text = @"No",
                        Action = decline,
                    },
                };
            }
        }

        private partial class BanchoDownloadDialog : PopupDialog
        {
            public BanchoDownloadDialog(string name, int ready, int missing, int sets, Action download, Action skip)
            {
                Icon = FontAwesome.Solid.Download;
                HeaderText = $@"Download {sets:N0} beatmap{(sets == 1 ? string.Empty : @"s")}?";
                BodyText = $@"{missing:N0} of the top plays of {name} are on beatmaps you don't have"
                           + (ready > 0 ? $@" ({ready:N0} others were added already)." : @".")
                           + @" Download them to add those plays too? Each play is added as soon as its beatmap is imported.";

                Buttons = new PopupDialogButton[]
                {
                    new PopupDialogOkButton
                    {
                        Text = $@"Yes, download {sets:N0} beatmap{(sets == 1 ? string.Empty : @"s")}",
                        Action = download,
                    },
                    new PopupDialogCancelButton
                    {
                        Text = @"No, skip those plays",
                        Action = skip,
                    },
                };
            }
        }
    }
}

//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.IO;
using Newtonsoft.Json;

namespace osu.Game.Patchsu
{
    internal sealed class PatchsuBuild
    {
        [JsonProperty(@"cliVersion")]
        public string? CliVersion { get; set; }

        [JsonProperty(@"osuCommit")]
        public string? OsuCommit { get; set; }

        [JsonProperty(@"osuBase")]
        public string? OsuBase { get; set; }

        [JsonProperty(@"osuTree")]
        public string? OsuTree { get; set; }

        public string OsuLine
        {
            get
            {
                string commit = OsuCommit!.Length > 10 ? OsuCommit[..10] : OsuCommit;
                return OsuBase != null ? $@"osu! {OsuBase} · {commit}" : $@"osu! {commit}";
            }
        }

        public static PatchsuBuild? Read()
        {
            string path = Path.Combine(AppContext.BaseDirectory, @"patchsu-build.json");

            if (!File.Exists(path))
                return null;

            try
            {
                return JsonConvert.DeserializeObject<PatchsuBuild>(File.ReadAllText(path));
            }
            catch
            {
                return null;
            }
        }
    }
}

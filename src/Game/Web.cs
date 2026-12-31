using Newtonsoft.Json.Linq;
using SSSpectator.Core;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SSSpectator {
    internal static class Web {
        private static readonly HttpClient Http = Create();

        private static HttpClient Create() {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SSSpectator/" + Plugin.Version);
            return client;
        }

        private static Task<string> _realm;

        // 順位とppはPPv3のもの。IDは一覧から調べ、調べられなければ公式サイトと同じ名前指定にする
        private static async Task<string> PPv3Realm() {
            try {
                var realms = JArray.Parse(await Http.GetStringAsync("https://scoresaber.com/api/v2/realms"));
                var id = (int?)realms.FirstOrDefault(r => (string)r["name"] == "PPv3")?["id"];
                if (id != null) return id.Value.ToString();
            } catch (Exception ex) {
                Plugin.Log.Debug("Realm lookup failed: " + ex.Message);
            }
            _realm = null; // 次の取得で調べ直す
            return "PPv3";
        }

        public static async Task<Profile> PlayerProfile(string playerId) {
            if (!Regex.IsMatch(playerId, "^[0-9A-Za-z_-]+$")) throw new InvalidDataException("bad player id");
            var json = JObject.Parse(await Http.GetStringAsync("https://scoresaber.com/api/v2/players/" + playerId + "/basic?realmId=" + await (_realm ?? (_realm = PPv3Realm()))));
            var stats = json["stats"] as JObject ?? (json["stats"] as JArray)?.FirstOrDefault() as JObject ?? new JObject();
            return new Profile {
                Name = (string)json["name"] ?? playerId,
                Country = ((string)json["country"] ?? "").ToUpperInvariant(),
                AvatarUrl = (string)json["avatar"] ?? "",
                Rank = (int?)stats["rank"] ?? 0,
                CountryRank = (int?)stats["countryRank"] ?? 0,
                PP = (double?)stats["totalPP"] ?? 0
            };
        }

        public static async Task<byte[]> Image(string url) {
            if (!url.StartsWith("https://", StringComparison.Ordinal)) throw new InvalidDataException("image url is not https");
            return await Http.GetByteArrayAsync(url);
        }

        // ひらがなを漢字に変換する(Google日本語入力のWeb API)。文節ごとの候補を返す
        public static async Task<System.Collections.Generic.List<System.Collections.Generic.List<string>>> Kanji(string kana) {
            var json = JArray.Parse(await Http.GetStringAsync("https://www.google.com/transliterate?langpair=ja-Hira|ja&text=" + Uri.EscapeDataString(kana)));
            return json.Select(segment => segment[1].Select(c => (string)c).ToList()).ToList();
        }

        // 持っていない譜面をBeatSaverから取得してCustomLevelsに展開する
        public static async Task DownloadMap(string hash, string customLevels) {
            if (!Regex.IsMatch(hash, "^[0-9A-Fa-f]{40}$")) throw new InvalidDataException("bad map hash");
            var map = JObject.Parse(await Http.GetStringAsync("https://api.beatsaver.com/maps/hash/" + hash));
            var version = map["versions"].FirstOrDefault(v => string.Equals((string)v["hash"], hash, StringComparison.OrdinalIgnoreCase));
            if (version == null) throw new InvalidDataException("map version is no longer on BeatSaver");
            var zip = await Http.GetByteArrayAsync((string)version["downloadURL"]);

            var folder = Path.GetFullPath(Path.Combine(customLevels, "spectate-" + hash.ToLowerInvariant()));
            var temp = folder + ".tmp";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            using (var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read)) {
                foreach (var entry in archive.Entries) {
                    // 譜面はフォルダ直下のファイルだけなので、それ以外は展開しない
                    if (entry.Name.Length == 0 || entry.FullName != entry.Name || entry.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                    using (var source = entry.Open())
                    using (var target = File.Create(Path.Combine(temp, entry.Name))) {
                        source.CopyTo(target);
                    }
                }
            }
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.Move(temp, folder);
        }
    }
}

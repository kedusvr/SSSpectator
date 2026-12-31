using System;
using System.Collections.Generic;
using System.Linq;

namespace SSSpectator.Core {
    public sealed class Profile {
        public string Name = "", Country = "", AvatarUrl = "";
        public int Rank, CountryRank;
        public double PP;
    }

    public static class Ranking {
        // countryがnullなら全員、指定があればその国だけをPP順に並べる。情報がまだない人は後ろ
        public static List<LivePlayer> Sort(IEnumerable<LivePlayer> players, Func<string, Profile> profile, string country) {
            return players
                .Where(p => country == null || profile(p.PlayerId)?.Country == country)
                .OrderByDescending(p => profile(p.PlayerId)?.PP ?? -1) // PPが多い順
                .ThenBy(p => p.PlayerId, StringComparer.Ordinal)
                .ToList();
        }

        public static List<string> Countries(IEnumerable<LivePlayer> players, Func<string, Profile> profile, string selected) {
            var set = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var p in players) {
                var country = profile(p.PlayerId)?.Country;
                if (!string.IsNullOrEmpty(country)) set.Add(country);
            }
            set.Add(selected); // 今オンラインの人がいなくても、選んだ国は残す
            return set.ToList();
        }
    }
}

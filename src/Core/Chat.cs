using System.Collections.Generic;

namespace SSSpectator.Core {
    public sealed class ChatEntry {
        public string Id = "", PlayerId = "", Name = "", Text = "";
        public long TimeMs;
    }

    // 観戦中の相手の部屋のチャット。再接続で同じ内容が届くのでIDで重複を除く
    public sealed class ChatLog {
        private const int Max = 50;
        private readonly List<ChatEntry> _items = new List<ChatEntry>();
        public IReadOnlyList<ChatEntry> Items => _items;

        public bool Add(ChatEntry entry) {
            if (entry.Text.Length == 0) return false;
            if (entry.Id.Length > 0 && _items.Exists(e => e.Id == entry.Id)) return false;
            int at = _items.Count;
            while (at > 0 && _items[at - 1].TimeMs > entry.TimeMs) at--;
            _items.Insert(at, entry);
            if (_items.Count > Max) _items.RemoveAt(0);
            return true;
        }

        public void Clear() => _items.Clear();

        // ScoreSaber modは名前が分からないとき "Player" を入れて送る
        public static bool IsPlaceholder(string name) => string.IsNullOrWhiteSpace(name) || name == "Player";

        // 1件1行。改行は詰め、長すぎる文は切る
        public static string Line(ChatEntry e, System.Func<string, string> lookup = null) {
            // 名前が付いてこないときはIDから調べる
            var name = !IsPlaceholder(e.Name) ? e.Name : lookup != null && e.PlayerId.Length > 0 ? lookup(e.PlayerId) : e.PlayerId;
            name = System.Text.RegularExpressions.Regex.Replace(name, "<[^>]*>", "");
            if (name.Length == 0) name = "viewer";
            var line = (name + ": " + e.Text).Replace('\r', ' ').Replace('\n', ' ');
            return line.Length > 90 ? line.Substring(0, 90) + "..." : line;
        }
    }
}

using System;
using System.Collections.Generic;

namespace SSSpectator.Core {
    // チャットの下書き。ローマ字をひらがなにし、漢字の候補を差し替えられる
    public sealed class Composer {
        public bool KanaMode = true;
        private string _fixed = "";   // 確定した分
        private string _kana = "";    // 変換できるひらがな
        private string _romaji = "";  // かなになる前の入力
        private List<string> _candidates;
        private int _index;
        public int Version { get; private set; }

        private static readonly Dictionary<string, string> Table = Build();

        private static Dictionary<string, string> Build() {
            var t = new Dictionary<string, string>();
            void Row(string consonant, string kana) {
                var vowels = "aiueo";
                var list = kana.Split(' ');
                for (int i = 0; i < 5; i++) if (list[i] != "_") t[consonant + vowels[i]] = list[i];
            }
            Row("", "あ い う え お"); Row("k", "か き く け こ"); Row("s", "さ し す せ そ"); Row("t", "た ち つ て と");
            Row("n", "な に ぬ ね の"); Row("h", "は ひ ふ へ ほ"); Row("m", "ま み む め も"); Row("y", "や _ ゆ いぇ よ");
            Row("r", "ら り る れ ろ"); Row("w", "わ うぃ _ うぇ を"); Row("g", "が ぎ ぐ げ ご"); Row("z", "ざ じ ず ぜ ぞ");
            Row("d", "だ ぢ づ で ど"); Row("b", "ば び ぶ べ ぼ"); Row("p", "ぱ ぴ ぷ ぺ ぽ");
            Row("f", "ふぁ ふぃ ふ ふぇ ふぉ"); Row("j", "じゃ じ じゅ じぇ じょ"); Row("v", "ゔぁ ゔぃ ゔ ゔぇ ゔぉ");
            Row("x", "ぁ ぃ ぅ ぇ ぉ"); Row("l", "ぁ ぃ ぅ ぇ ぉ");
            foreach (var p in new[] { "k:き", "s:し", "t:ち", "n:に", "h:ひ", "m:み", "r:り", "g:ぎ", "z:じ", "d:ぢ", "b:び", "p:ぴ", "j:じ" }) {
                var c = p.Substring(0, 1); var k = p.Substring(2);
                Row(c + "y", $"{k}ゃ {k}ぃ {k}ゅ {k}ぇ {k}ょ");
            }
            Row("sh", "しゃ し しゅ しぇ しょ"); Row("ch", "ちゃ ち ちゅ ちぇ ちょ"); Row("th", "てゃ てぃ てゅ てぇ てょ");
            t["tsu"] = "つ"; t["xtsu"] = "っ"; t["xtu"] = "っ"; t["ltu"] = "っ"; t["xya"] = "ゃ"; t["xyu"] = "ゅ"; t["xyo"] = "ょ";
            t["-"] = "ー"; t["."] = "。"; t[","] = "、"; t["?"] = "？"; t["!"] = "！";
            return t;
        }

        public string Text => _fixed + (_candidates != null ? _candidates[_index] : _kana) + _romaji;

        public void Type(char c) {
            if (_candidates != null) Commit();
            if (!KanaMode) {
                Flush();
                _fixed += _kana + c;
                _kana = "";
            } else {
                _romaji += c;
                Resolve();
            }
            Version++;
        }

        private void Resolve() {
            while (_romaji.Length > 0) {
                // nnは次の文字を見て決める(konnichiha は こんにちは)
                if (_romaji == "nn") return;
                if (_romaji.StartsWith("nn", StringComparison.Ordinal)) {
                    _kana += "ん";
                    _romaji = _romaji.Substring("aiueoy".IndexOf(_romaji[2]) >= 0 ? 1 : 2);
                    continue;
                }
                if (Table.TryGetValue(_romaji, out var kana)) { _kana += kana; _romaji = ""; return; }
                if (_romaji.Length >= 2 && _romaji[0] == 'n' && "aiueoyn".IndexOf(_romaji[1]) < 0) {
                    _kana += "ん"; _romaji = _romaji.Substring(1); continue;
                }
                if (_romaji.Length >= 2 && _romaji[0] == _romaji[1] && char.IsLetter(_romaji[0]) && "aiueon".IndexOf(_romaji[0]) < 0) {
                    _kana += "っ"; _romaji = _romaji.Substring(1); continue;
                }
                foreach (var key in Table.Keys) if (key.StartsWith(_romaji, StringComparison.Ordinal)) return;
                _kana += _romaji[0];
                _romaji = _romaji.Substring(1);
            }
        }

        // 打ちかけのローマ字を片付ける
        public void Flush() {
            if (_romaji.Length == 0) return;
            _kana += _romaji == "n" || _romaji == "nn" ? "ん" : _romaji;
            _romaji = "";
        }

        private void Commit() {
            _fixed += _candidates[_index];
            _candidates = null;
            _kana = "";
        }

        public void Delete() {
            if (_candidates != null) _candidates = null; // ひらがなに戻す
            else if (_romaji.Length > 0) _romaji = _romaji.Substring(0, _romaji.Length - 1);
            else if (_kana.Length > 0) _kana = _kana.Substring(0, _kana.Length - 1);
            else if (_fixed.Length > 0) _fixed = _fixed.Substring(0, _fixed.Length - 1);
            Version++;
        }

        public void Clear() {
            _fixed = _kana = _romaji = "";
            _candidates = null;
            Version++;
        }

        // 変換前のひらがな(なければ空)
        public string Reading { get { if (_candidates == null) Flush(); return _kana; } }
        public bool HasCandidates => _candidates != null;

        public void NextCandidate() {
            if (_candidates == null) return;
            _index = (_index + 1) % _candidates.Count;
            Version++;
        }

        // segmentsは文節ごとの候補。n番目の文は、各文節のn番目の候補(足りなければ最後)
        public void SetCandidates(List<List<string>> segments) {
            var list = new List<string>();
            int count = 0;
            foreach (var s in segments) count = Math.Max(count, s.Count);
            for (int i = 0; i < count; i++) {
                var text = "";
                foreach (var s in segments) if (s.Count > 0) text += s[Math.Min(i, s.Count - 1)];
                if (!list.Contains(text)) list.Add(text);
            }
            if (list.Count == 0) return;
            if (!list.Contains(_kana)) list.Add(_kana);
            _candidates = list;
            _index = 0;
            Version++;
        }
    }
}

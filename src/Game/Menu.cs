using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.GameplaySetup;
using SSSpectator.Core;
using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SSSpectator {
    // 曲選択画面の左パネル(MODSタブ)に出る一覧
    internal class Menu {
        private const int Rows = 5;
        private static Menu _instance;
        private readonly Spectator _spectator;
        private int _page;

        [UIComponent("status")] private TextMeshProUGUI _status = null;
        [UIComponent("country")] private TextMeshProUGUI _countryLabel = null;
        [UIComponent("mode")] private Button _mode = null;
        [UIComponent("left")] private Button _left = null;
        [UIComponent("right")] private Button _right = null;
        [UIComponent("delay")] private Button _delay = null;
        [UIComponent("chat")] private Button _chat = null;

        [UIObject("row0")] private GameObject _row0 = null;
        [UIObject("row1")] private GameObject _row1 = null;
        [UIObject("row2")] private GameObject _row2 = null;
        [UIObject("row3")] private GameObject _row3 = null;
        [UIObject("row4")] private GameObject _row4 = null;
        [UIComponent("rank0")] private TextMeshProUGUI _rank0 = null;
        [UIComponent("rank1")] private TextMeshProUGUI _rank1 = null;
        [UIComponent("rank2")] private TextMeshProUGUI _rank2 = null;
        [UIComponent("rank3")] private TextMeshProUGUI _rank3 = null;
        [UIComponent("rank4")] private TextMeshProUGUI _rank4 = null;
        [UIComponent("avatar0")] private Image _avatar0 = null;
        [UIComponent("avatar1")] private Image _avatar1 = null;
        [UIComponent("avatar2")] private Image _avatar2 = null;
        [UIComponent("avatar3")] private Image _avatar3 = null;
        [UIComponent("avatar4")] private Image _avatar4 = null;
        [UIComponent("flag0")] private Image _flag0 = null;
        [UIComponent("flag1")] private Image _flag1 = null;
        [UIComponent("flag2")] private Image _flag2 = null;
        [UIComponent("flag3")] private Image _flag3 = null;
        [UIComponent("flag4")] private Image _flag4 = null;
        [UIComponent("name0")] private TextMeshProUGUI _name0 = null;
        [UIComponent("name1")] private TextMeshProUGUI _name1 = null;
        [UIComponent("name2")] private TextMeshProUGUI _name2 = null;
        [UIComponent("name3")] private TextMeshProUGUI _name3 = null;
        [UIComponent("name4")] private TextMeshProUGUI _name4 = null;
        [UIComponent("pp0")] private TextMeshProUGUI _pp0 = null;
        [UIComponent("pp1")] private TextMeshProUGUI _pp1 = null;
        [UIComponent("pp2")] private TextMeshProUGUI _pp2 = null;
        [UIComponent("pp3")] private TextMeshProUGUI _pp3 = null;
        [UIComponent("pp4")] private TextMeshProUGUI _pp4 = null;
        [UIComponent("state0")] private TextMeshProUGUI _state0 = null;
        [UIComponent("state1")] private TextMeshProUGUI _state1 = null;
        [UIComponent("state2")] private TextMeshProUGUI _state2 = null;
        [UIComponent("state3")] private TextMeshProUGUI _state3 = null;
        [UIComponent("state4")] private TextMeshProUGUI _state4 = null;

        // 表示の設定は次回に引き継ぐ
        private static bool CountryMode {
            get => PlayerPrefs.GetInt("SSSpectator.CountryMode", 0) == 1;
            set { PlayerPrefs.SetInt("SSSpectator.CountryMode", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        private static string Country {
            get => PlayerPrefs.GetString("SSSpectator.Country", "JP");
            set { PlayerPrefs.SetString("SSSpectator.Country", value); PlayerPrefs.Save(); }
        }

        private Menu(Spectator spectator) {
            _spectator = spectator;
            spectator.Changed += Redraw;
            spectator.ListVisible = () => _status != null && _status.gameObject.activeInHierarchy;
        }

        public static void Register(Spectator spectator) {
            if (_instance == null) _instance = new Menu(spectator);
            GameplaySetup.Instance.RemoveTab("SS Spectate");
            GameplaySetup.Instance.AddTab("SS Spectate", "SSSpectator.Menu.bsml", _instance, MenuType.Solo);
        }

        [UIAction("#post-parse")] private void Parsed() => Redraw();
        [UIAction("cycle")] private void Cycle() => _spectator.CycleDelay();
        [UIAction("refresh")] private void Refresh() { _spectator.Directory.RetryFailed(); _spectator.Connect(); Redraw(); }
        [UIAction("chat")] private void Chat() => _spectator.ToggleChat();
        [UIAction("stop")] private void Stop() => _spectator.StopFollowing();
        [UIAction("prev")] private void Prev() { _page--; Redraw(); }
        [UIAction("next")] private void Next() { _page++; Redraw(); }
        [UIAction("mode")] private void Mode() { CountryMode = !CountryMode; _page = 0; Redraw(); }
        [UIAction("left")] private void Left() => ChangeCountry(-1);
        [UIAction("right")] private void Right() => ChangeCountry(1);
        [UIAction("s0")] private void S0() => Select(0);
        [UIAction("s1")] private void S1() => Select(1);
        [UIAction("s2")] private void S2() => Select(2);
        [UIAction("s3")] private void S3() => Select(3);
        [UIAction("s4")] private void S4() => Select(4);

        private void ChangeCountry(int step) {
            var countries = Ranking.Countries(_spectator.Players, _spectator.Directory.Get, Country);
            int index = countries.IndexOf(Country);
            Country = countries[(index + step + countries.Count) % countries.Count];
            _page = 0;
            Redraw();
        }

        // 表示中に並びが変わっても、押した行に出ていた相手を選ぶ
        private readonly string[] _shown = new string[Rows];

        private void Select(int row) {
            if (_shown[row] != null) _spectator.Follow(_shown[row]);
        }

        private void Redraw() {
            if (_status == null || !_status.gameObject.activeInHierarchy) return; // 閉じている間は何もしない
            var rows = new[] { _row0, _row1, _row2, _row3, _row4 };
            var ranks = new[] { _rank0, _rank1, _rank2, _rank3, _rank4 };
            var avatars = new[] { _avatar0, _avatar1, _avatar2, _avatar3, _avatar4 };
            var flags = new[] { _flag0, _flag1, _flag2, _flag3, _flag4 };
            var names = new[] { _name0, _name1, _name2, _name3, _name4 };
            var pps = new[] { _pp0, _pp1, _pp2, _pp3, _pp4 };
            var states = new[] { _state0, _state1, _state2, _state3, _state4 };

            var directory = _spectator.Directory;
            foreach (var p in _spectator.Players) directory.Request(p.PlayerId);
            bool byCountry = CountryMode;
            var players = Ranking.Sort(_spectator.Players, directory.Get, byCountry ? Country : null);

            int pages = Math.Max(1, (players.Count + Rows - 1) / Rows);
            _page = Math.Max(0, Math.Min(_page, pages - 1));
            var loading = directory.Pending > 0 ? $"  loading {directory.Pending}" : "";
            _status.text = $"{_spectator.Status}\nOnline: {players.Count}  ({_page + 1}/{pages}){loading}";
            SetText(_mode, byCountry ? "Country" : "World");
            SetText(_delay, $"Delay: {_spectator.Delay}s");
            SetText(_chat, _spectator.ChatEnabled ? "Chat: ON" : "Chat: OFF");
            _countryLabel.text = byCountry ? Country : "--";
            _left.interactable = _right.interactable = byCountry;

            var visible = players.Skip(_page * Rows).Take(Rows).ToList();
            for (int i = 0; i < Rows; i++) {
                var player = i < visible.Count ? visible[i] : null;
                _shown[i] = player?.PlayerId;
                rows[i].SetActive(player != null);
                if (player == null) continue;

                var info = directory.Get(player.PlayerId);
                if (info == null) directory.Request(player.PlayerId, true);
                int rank = info == null ? 0 : byCountry ? info.CountryRank : info.Rank;
                ranks[i].text = rank > 0 ? "#" + rank : "#-";
                names[i].richText = false; // 名前にタグが含まれていても解釈しない
                names[i].overflowMode = TextOverflowModes.Ellipsis;
                names[i].enableWordWrapping = false;
                names[i].text = (player.PlayerId == _spectator.Following ? "> " : "") + (info?.Name ?? player.PlayerId);
                pps[i].text = info == null ? "" : info.PP.ToString("N2", System.Globalization.CultureInfo.InvariantCulture) + "pp";
                states[i].text = player.Playing ? "PLAYING" : "idle";
                states[i].color = player.Playing ? new Color(0.35f, 1f, 0.45f) : new Color(0.55f, 0.55f, 0.55f);

                var country = info?.Country ?? "";
                SetImage(avatars[i], info == null ? null : directory.Image(info.AvatarUrl, true));
                SetImage(flags[i], country.Length == 2 ? directory.Image("https://flagcdn.com/w80/" + country.ToLowerInvariant() + ".png", false) : null);
            }
        }

        private static void SetText(Button button, string text) => button.GetComponentInChildren<TextMeshProUGUI>().text = text;

        private static void SetImage(Image image, Sprite sprite) {
            image.enabled = sprite != null;
            if (sprite == null) return;
            image.sprite = sprite;
            image.preserveAspect = true;
        }
    }
}

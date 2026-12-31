using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.FloatingScreen;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using SSSpectator.Core;
using System;
using System.Linq;
using System.Reflection;
using System.Security;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Screen = BeatSaberMarkupLanguage.FloatingScreen.FloatingScreen;

namespace SSSpectator {
    // リプレイ中に出すチャット窓。下のハンドルをつかむと動かせて、位置は次回も同じ
    internal class ChatPanel : BSMLViewController {
        private static readonly string[] KeyRows = { "1234567890", "qwertyuiop", "asdfghjkl-", "zxcvbnm,.?" };
        private Spectator _spectator;
        private Screen _screen;
        private string _place; // 位置の保存先。メニューとリプレイで別

        [UIComponent("log")] private TextMeshProUGUI _log = null;
        [UIComponent("state")] private TextMeshProUGUI _state = null;
        [UIComponent("draft")] private TextMeshProUGUI _draft = null;
        [UIObject("main")] private GameObject _main = null;
        [UIObject("board")] private GameObject _board = null;

        public override string Content {
            get {
                var keys = string.Join("", KeyRows.Select(row => Row(row.Select(c => Key(c.ToString(), 9f)))));
                var functions = Row(new[] { Key("!", 7f), Key("かな/ABC", 17f), Key("空白", 13f), Key("削除", 13f), Key("変換", 13f), Key("送信", 13f), Key("閉じる", 14f) });
                return @"<vertical bg='round-rect-panel' pad='2' spacing='1' child-expand-height='false' pref-width='104'>
  <text text='Spectator chat' align='Center' font-size='4'/>
  <text id='log' text='' align='BottomLeft' font-size='3.2' word-wrapping='true'/>
  <text id='state' text='' align='Center' font-size='2.8' word-wrapping='true'/>
  <horizontal id='main' spacing='1'>
    <button text='入力' on-click='type' pref-height='7'/>
    <button text='GG' on-click='gg' pref-height='7'/>
    <button text='Nice!' on-click='nice' pref-height='7'/>
  </horizontal>
  <vertical id='board' spacing='0.3' child-expand-height='false'>
    <text id='draft' text='' align='Left' font-size='3.6' word-wrapping='true'/>
    " + keys + functions + @"
  </vertical>
</vertical>";
            }
        }

        private static string Row(System.Collections.Generic.IEnumerable<string> keys) => "<horizontal spacing='0.3'>" + string.Join("", keys) + "</horizontal>";

        private static string Key(string label, float width) =>
            "<button text='" + SecurityElement.Escape(label) + "' font-size='3.2' pref-width='" + width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "' pref-height='6.5'/>";

        public static ChatPanel Open(Spectator spectator, bool inReplay) {
            // 曲選択では画面の上、リプレイでは左前が最初の位置
            var place = inReplay ? "" : "Menu";
            var position = new Vector3(Load(place + "X", inReplay ? -2f : 0f), Load(place + "Y", inReplay ? 1.3f : 2.9f), Load(place + "Z", inReplay ? 2f : 3.2f));
            var rotation = Quaternion.Euler(Load(place + "Pitch", inReplay ? 0f : -18f), Load(place + "Yaw", inReplay ? -45f : 0f), 0f);
            var screen = Screen.CreateFloatingScreen(new Vector2(110f, 72f), true, position, rotation, 0f, false);
            UnityEngine.Object.DontDestroyOnLoad(screen.gameObject); // 場面が切り替わっても残す
            screen.HandleSide = Screen.Side.Bottom;
            // ハンドルは透明だと狙いにくいので、大きくして、狙うと光るようにする
            screen.HighlightHandle = true;
            screen.Handle.transform.localPosition = new Vector3(0f, -42f, 0f); // キーに重ならない位置
            screen.Handle.transform.localScale = new Vector3(90f, 10f, 10f);
            var panel = BeatSaberUI.CreateViewController<ChatPanel>();
            panel._spectator = spectator;
            panel._screen = screen;
            panel._place = place;
            screen.HandleGrabbed += panel.Grabbed;
            screen.HandleReleased += panel.Released;
            screen.SetRootViewController(panel, ViewController.AnimationType.None);
            return panel;
        }

        private static float Load(string key, float fallback) => PlayerPrefs.GetFloat("SSSpectator.Chat" + key, fallback);
        private static void Save(string key, float value) => PlayerPrefs.SetFloat("SSSpectator.Chat" + key, value);

        // つかんでいる間は、標準のゆっくりした追従を上書きして手にすぐ付いてくるようにする
        private const float MoveGain = 2.5f;   // 手を動かした距離の何倍動くか
        private const float StickSpeed = 3f;   // スティックでの前後移動(m/秒)
        private Component _hand;
        private Vector3 _offset, _handStart;
        private Quaternion _turn;
        private float _depth;

        private void Grabbed(object sender, FloatingScreenHandleEventArgs args) {
            _hand = Read(args.Pointer, "lastSelectedVrController") as Component;
            if (_hand == null) return; // 取れない版では標準の動きのまま
            _offset = _hand.transform.InverseTransformPoint(_screen.transform.position);
            _turn = Quaternion.Inverse(_hand.transform.rotation) * _screen.transform.rotation;
            _handStart = _hand.transform.position;
            _depth = 0f;
        }

        private void Released(object sender, FloatingScreenHandleEventArgs args) {
            _hand = null;
            SavePosition();
        }

        private void SavePosition() {
            var t = _screen.transform;
            Save(_place + "X", t.position.x);
            Save(_place + "Y", t.position.y);
            Save(_place + "Z", t.position.z);
            Save(_place + "Pitch", t.rotation.eulerAngles.x);
            Save(_place + "Yaw", t.rotation.eulerAngles.y);
            PlayerPrefs.Save();
        }

        // 標準の追従はUpdateで動くので、そのあとで上書きする
        private void LateUpdate() {
            if (_hand == null || _screen == null) return;
            if (Read(_hand, "thumbstick") is Vector2 stick) _depth += stick.y * StickSpeed * Time.unscaledDeltaTime;
            var hand = _hand.transform;
            var position = hand.TransformPoint(_offset) + (hand.position - _handStart) * (MoveGain - 1f) + hand.forward * _depth;
            _screen.transform.SetPositionAndRotation(position, hand.rotation * _turn);
        }

        private static object Read(object target, string name) {
            if (target == null) return null;
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = target.GetType();
            var property = type.GetProperty(name, any);
            return property != null ? property.GetValue(target) : type.GetField(name, any)?.GetValue(target);
        }

        public void Close() {
            _hand = null;
            // シーンが先に閉じて消えていることがある
            if (_screen == null) return;
            SavePosition();
            UnityEngine.Object.Destroy(_screen.gameObject);
            _screen = null;
        }

        public void Redraw() {
            if (_log == null) return;
            var items = _spectator.Chat.Items;
            int lines = _spectator.Typing ? 2 : 6;
            _log.richText = false; // 他人の文章のタグは解釈しない
            _log.text = items.Count == 0 ? "No messages yet"
                : string.Join("\n", items.Skip(Mathf.Max(0, items.Count - lines)).Select(e => ChatLog.Line(e, _spectator.Name)));
            _state.richText = false;
            _state.text = _spectator.ChatStatus;
            _draft.richText = false;
            _draft.text = (_spectator.Draft.KanaMode ? "[かな] " : "[ABC] ") + _spectator.Draft.Text + "_";
            _main.SetActive(!_spectator.Typing);
            _board.SetActive(_spectator.Typing);
        }

        [UIAction("#post-parse")]
        private void Parsed() {
            // ボタンはKeyRowsの順、そのあと機能キーの順に並んでいる
            var buttons = _board.GetComponentsInChildren<Button>(true);
            var actions = KeyRows.SelectMany(row => row).Select(c => (Action)(() => _spectator.Draft.Type(c))).ToList();
            var draft = _spectator.Draft;
            actions.Add(() => draft.Type('!'));
            actions.Add(() => { draft.Flush(); draft.KanaMode = !draft.KanaMode; });
            actions.Add(() => draft.Type(' '));
            actions.Add(() => draft.Delete());
            actions.Add(() => _spectator.Convert());
            actions.Add(() => Submit());
            actions.Add(() => _spectator.Typing = false); // 下書きは残る
            for (int i = 0; i < buttons.Length && i < actions.Count; i++) {
                var action = actions[i];
                buttons[i].onClick.AddListener(() => { action(); Redraw(); });
            }
            Redraw();
        }

        private void Submit() {
            _spectator.Draft.Flush();
            if (!_spectator.SendChat(_spectator.Draft.Text)) return;
            _spectator.Draft.Clear();
            _spectator.Typing = false;
        }

        [UIAction("type")] private void Typing() { _spectator.Typing = true; Redraw(); }
        [UIAction("gg")] private void Gg() => _spectator.SendChat("GG");
        [UIAction("nice")] private void Nice() => _spectator.SendChat("Nice!");
    }
}

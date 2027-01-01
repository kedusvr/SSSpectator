using BeatLeader.Models;
using BeatLeader.Replayer;
using SSSpectator.Core;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SSSpectator {
    // 一覧の受信、相手のプレイの受信、連続再生を管理する
    internal class Spectator : MonoBehaviour {
        private const float MinSeconds = 10f; // これより短いプレイ(すぐリスタートなど)は飛ばす

        private readonly ConcurrentQueue<Action> _main = new ConcurrentQueue<Action>();
        private readonly Dictionary<string, Task> _downloads = new Dictionary<string, Task>();
        private LudusClient _client;
        private Play _next;       // 次に再生するプレイ(常に最新の1件)
        private bool _busy;       // 再生の準備中または再生中
        private int _generation;  // 相手の切り替えや停止を検出する
        private bool _afterSongOnly; // ライブ再生に失敗した場合

        public List<LivePlayer> Players { get; private set; } = new List<LivePlayer>();
        public string Following { get; private set; }
        public string Status { get; private set; } = "Press Refresh to connect";
        public event Action Changed;

        public ChatLog Chat { get; } = new ChatLog();
        public string ChatStatus { get; private set; } = "";
        private ChatPanel _panel;
        private string _pendingText, _localPlayerId; // 送信して、返ってくるのを待っている文
        private float _pendingUntil;

        public bool ChatEnabled {
            get => PlayerPrefs.GetInt("SSSpectator.Chat", 1) == 1;
            private set { PlayerPrefs.SetInt("SSSpectator.Chat", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public Composer Draft { get; } = new Composer();
        private Task<List<List<string>>> _conversion;
        private int _conversionVersion;

        // 観戦していないときは何もしないための状態
        public Func<bool> ListVisible = () => false; // 一覧タブが表示中か
        private bool _wasVisible, _resume;
        private float _checkAt, _hiddenSince, _ownPlaySince;

        private static bool InGame() => SceneManager.GetSceneByName("GameCore").isLoaded;

        private void CheckIdle() {
            if (Time.realtimeSinceStartup < _checkAt) return;
            float now = Time.realtimeSinceStartup;
            _checkAt = now + 0.25f;

            // 自分で曲を遊び始めたら観戦をやめる(場面の切り替わり中を除くため3秒待つ)
            if (Following != null && !_busy && InGame() && !ReplayerLauncher.IsStartedAsReplay) {
                if (_ownPlaySince == 0f) _ownPlaySince = now;
                else if (now - _ownPlaySince > 3f) StopFollowing();
            } else _ownPlaySince = 0f;

            bool visible = ListVisible();
            if (visible) {
                _hiddenSince = 0f;
                if (!_wasVisible) {
                    if (_resume) { _resume = false; Connect(); }
                    Changed?.Invoke();
                }
            } else if (Following == null && _client != null) {
                // 一覧を閉じていて観戦もしていなければ、通信を切る
                if (_hiddenSince == 0f) _hiddenSince = now;
                else if (now - _hiddenSince > 2f) Disconnect();
            }
            _wasVisible = visible;
        }

        private void Disconnect() {
            _client.Dispose();
            _client = null;
            _resume = true;
            _hiddenSince = 0f;
            Players = new List<LivePlayer>();
            Directory.CancelPending();
        }

        private void Start() => ChatSender.ServerError += OnChatError;

        private void OnChatError(string error) {
            if (_pendingText == null) return;
            _pendingText = null;
            SetChatStatus(error);
        }

        public void Convert() {
            if (Draft.HasCandidates) { Draft.NextCandidate(); SetChatStatus(""); return; }
            var reading = Draft.Reading;
            if (reading.Length == 0 || _conversion != null) return;
            _conversionVersion = Draft.Version;
            _conversion = Web.Kanji(reading);
            SetChatStatus("Converting...");
        }

        private void FinishConversion() {
            var done = _conversion;
            _conversion = null;
            if (done.IsFaulted || done.IsCanceled) {
                Plugin.Log.Error(done.Exception ?? new Exception("conversion canceled"));
                SetChatStatus("Conversion failed");
                return;
            }
            // 待っている間に打ち直した場合は捨てる
            if (_conversionVersion == Draft.Version) Draft.SetCandidates(done.Result);
            SetChatStatus("");
        }

        public void ToggleChat() {
            ChatEnabled = !ChatEnabled;
            Changed?.Invoke();
        }

        public bool SendChat(string text) {
            text = (text ?? "").Trim();
            if (text.Length == 0 || Following == null) return false;
            if (text.Length > 200) text = text.Substring(0, 200);
            var error = ChatSender.Send("player:" + Following, text, Name, out var localId);
            _pendingText = error == null ? text : null;
            _localPlayerId = localId;
            _pendingUntil = Time.realtimeSinceStartup + 6f;
            SetChatStatus(error ?? "Sending...");
            return error == null;
        }

        private void SetChatStatus(string status) {
            ChatStatus = status;
            if (_panel != null) _panel.Redraw();
        }

        private void OnChat(string owner, ChatEntry entry) {
            if (owner != Following || !Chat.Add(entry)) return;
            // 自分の文が相手の部屋から返ってきたら、届いたと確認できる
            if (_pendingText != null && entry.PlayerId == _localPlayerId && entry.Text == _pendingText) {
                _pendingText = null;
                ChatStatus = "Sent";
            }
            if (_panel != null) _panel.Redraw();
        }

        private void ClearChat() {
            Chat.Clear();
            Draft.Clear();
            Typing = false;
            _pendingText = null;
            SetChatStatus("");
        }

        public bool Typing { get; set; } // キーボードを開いているか
        private bool _panelInReplay;
        private float _chatCheckAt;

        // 相手を選んでいる間は、曲選択でも曲の合間でもチャット欄を出しておく。
        // 自分で曲を遊んでいる間だけは隠す
        private void UpdateChatPanel() {
            if (Following == null) { CloseChat(); return; }
            if (Time.realtimeSinceStartup < _chatCheckAt) return;
            _chatCheckAt = Time.realtimeSinceStartup + 0.25f;

            bool playing = InGame(); // 全オブジェクトの走査は重いので場面で判定する
            bool replay = playing && ReplayerLauncher.IsStartedAsReplay;
            if (Following == null || !ChatEnabled || (playing && !replay) || ReplayerMenuLoader.Instance == null) {
                CloseChat();
                return;
            }
            if (_panel != null && _panelInReplay == replay) return;
            CloseChat(); // メニューとリプレイで置き場所が違う
            try {
                _panel = ChatPanel.Open(this, replay);
                _panelInReplay = replay;
                // 送るときに使えるよう、自分の名前を先に調べておく
                var me = ChatSender.LocalPlayerId();
                if (me.Length > 0) Directory.Request(me, true);
            } catch (Exception ex) {
                Plugin.Log.Error(ex);
                _chatCheckAt = Time.realtimeSinceStartup + 10f; // 失敗が続かないように間を空ける
            }
        }

        public void CloseChat() {
            if (_panel == null) return;
            try { _panel.Close(); }
            catch (Exception ex) { Plugin.Log.Error(ex); }
            _panel = null;
        }

        public void Connect() {
            _client?.Dispose();
            var client = new LudusClient(Plugin.Version);
            _client = client;
            client.Status += s => Post(client, () => { Plugin.Log.Info(s); SetStatus(s == "Connected" && Following != null ? "Following " + Name(Following) + " - waiting for data" : s); });
            client.ChatReceived += (owner, entry) => Post(client, () => OnChat(owner, entry));
            client.PlayersChanged += list => Post(client, () => {
                Players = list;
                Changed?.Invoke();
            });
            client.Plays.Started += play => Post(client, () => OnStarted(play));
            client.Plays.Finished += play => Post(client, () => OnFinished(play));
            if (Following != null) client.Follow(Following);
            client.Start();
        }

        public void Follow(string playerId) {
            if (_client == null) Connect();
            if (playerId != Following) { ChatSender.Leave(); ClearChat(); }
            Following = playerId;
            _next = null;
            _generation++;
            _client.Follow(playerId);
            SetStatus("Following " + Name(playerId) + " - waiting for data");
        }

        public void StopFollowing() {
            Following = null;
            _next = null;
            _generation++;
            _client?.Follow(null);
            ChatSender.Leave();
            ClearChat();
            SetStatus("Stopped");
        }

        public PlayerDirectory Directory { get; } = new PlayerDirectory();
        private float _redrawAt;

        public string Name(string playerId) {
            var info = Directory.Get(playerId);
            if (info == null) Directory.Request(playerId, true);
            return info?.Name ?? playerId;
        }

        private void Post(LudusClient client, Action action) => _main.Enqueue(() => { if (client == _client) action(); });

        private void SetStatus(string status) { Status = status; Changed?.Invoke(); }

        // 何秒遅れで再生するか
        public int Delay {
            get => PlayerPrefs.GetInt("SSSpectator.Delay", 5);
            private set => PlayerPrefs.SetInt("SSSpectator.Delay", value);
        }

        public void CycleDelay() {
            var choices = new[] { 0, 1, 3, 5, 8, 12 };
            Delay = choices[(Array.IndexOf(choices, Delay) + 1) % choices.Length];
            Changed?.Invoke();
        }

        private void OnStarted(Play play) {
            if (play.PlayerId != Following) return;
            Plugin.Log.Info("Receiving play " + play.MapHash);
            _next = play;
            EnsureMap(play.MapHash); // 再生に備えて先に譜面を取得しておく
            SetStatus("Receiving " + Name(play.PlayerId) + "'s current song...");
        }

        private void OnFinished(Play play) {
            if (play.PlayerId != Following) return;
            Plugin.Log.Info($"Play received: {play.Poses.Count} frames, {play.Notes.Count} notes, completion {play.Completion}");
            // すぐリスタートしたプレイなどは、まだ開いていなければ飛ばす
            if (play == _next && play.Duration < MinSeconds) _next = null;
        }

        private void Update() {
            while (_main.TryDequeue(out var action)) action();
            CheckIdle();
            if (Following != null || _wasVisible) Directory.Tick();
            UpdateChatPanel();
            if (_conversion != null && _conversion.IsCompleted) FinishConversion();
            if (_pendingText != null && Time.realtimeSinceStartup > _pendingUntil) {
                _pendingText = null;
                SetChatStatus("Not confirmed - it may not have arrived");
            }
            if (Directory.Dirty && Time.realtimeSinceStartup >= _redrawAt) {
                Directory.Dirty = false;
                _redrawAt = Time.realtimeSinceStartup + 0.3f;
                Changed?.Invoke();
                if (_panel != null) _panel.Redraw(); // チャットの名前が分かったら書き直す
            }
            if (!_busy && _next != null && Buffered(_next) && InMenu()) {
                var play = _next;
                _next = null;
                _busy = true;
                StartCoroutine(Run(play, _client, _generation));
            }
        }

        private bool Buffered(Play play) {
            lock (_client.Gate) {
                if (play.Poses.Count < 2) return false;
                // ライブで継ぎ足せない場合は、曲が終わるまで待つ
                return play.Ended || (!_afterSongOnly && play.Duration >= Delay);
            }
        }

        private static bool InMenu() {
            return ReplayerMenuLoader.Instance != null && !ReplayerLauncher.IsStartedAsReplay
                && !InGame()
                && SongCore.Loader.AreSongsLoaded;
        }

        private Task EnsureMap(string hash) {
            if (SongCore.Loader.GetLevelByHash(hash.ToUpperInvariant()) != null) return Task.CompletedTask;
            if (_downloads.TryGetValue(hash, out var running) && !running.IsFaulted) return running;
            var folder = Path.Combine(IPA.Utilities.UnityGame.InstallPath, "Beat Saber_Data", "CustomLevels");
            return _downloads[hash] = Task.Run(() => Web.DownloadMap(hash, folder));
        }

        private IEnumerator Run(Play play, LudusClient client, int generation) {
            yield return new WaitForSeconds(1f); // 画面の切り替わりを待つ

            if (SongCore.Loader.GetLevelByHash(play.MapHash.ToUpperInvariant()) == null) {
                SetStatus("Downloading map...");
                var download = EnsureMap(play.MapHash);
                yield return new WaitUntil(() => download.IsCompleted);
                if (download.IsFaulted) { Fail("Map download failed", download.Exception); yield break; }
                SongCore.Loader.Instance.RefreshSongs(false);
                yield return null;
                yield return new WaitUntil(() => !SongCore.Loader.AreSongsLoading);
                _downloads.Remove(play.MapHash);
            }
            if (generation != _generation) { _busy = false; yield break; }
            if (InGame()) { _busy = false; yield break; } // 自分で遊び始めた場合は再生しない

            // 遅れが短いときは、ノーツの判定を待たずにすぐ渡す
            int delay = Delay;
            var feed = new LiveFeed(play, delay >= 3 ? 2f : 0f);
            // 残りがこの秒数を切ったら一時停止し、resume秒たまったら再開する。0秒設定では少し追い越しても止めない
            float pauseAt = delay >= 3 ? 1f : delay >= 1 ? 0.1f : -1.5f;
            float resume = Mathf.Max(delay, 0.3f);
            var poses = new List<PoseFrame>();
            var notes = new List<Note>();
            var name = Name(play.PlayerId);
            var settings = ReplayerSettings.UserSettings;
            bool exitSetting = settings.ExitReplayAutomatically;
            bool finished = false;
            Action<ReplayLaunchData> onFinished = _ => finished = true;
            Task<bool> start;
            try {
                settings.ExitReplayAutomatically = true;
                ReplayerLauncher.ReplayWasFinishedEvent += onFinished;
                BeatLeader.Models.Replay.Replay replay;
                lock (client.Gate) {
                    feed.Take(poses, notes);
                    replay = Converter.Convert(play, poses, notes, name);
                }
                start = ReplayerMenuLoader.Instance.StartReplayAsync(replay, settings: settings);
            } catch (Exception ex) {
                Restore();
                Fail("Could not start replay", ex);
                yield break;
            }
            yield return new WaitUntil(() => start.IsCompleted);
            if (start.IsFaulted || !start.Result) {
                Restore();
                Fail("Could not start replay", start.Exception);
                yield break;
            }

            LiveAppender live = null;
            bool liveFailed = false, pausedByUs = false, endSet = false, caughtUp = false, ended = false;
            float reached = 0f, end = feed.Latest;
            float deadline = Time.realtimeSinceStartup + 30f;
            float lastData = Time.realtimeSinceStartup;
            AudioTimeSyncController audio = null;
            while (!finished) {
                if (audio == null || !audio.isActiveAndEnabled) {
                    audio = Resources.FindObjectsOfTypeAll<AudioTimeSyncController>().FirstOrDefault(c => c.isActiveAndEnabled);
                    if (audio == null && reached == 0f && Time.realtimeSinceStartup > deadline) {
                        Restore();
                        Fail("Replay did not open", null);
                        yield break;
                    }
                }
                if (audio != null) {
                    reached = Mathf.Max(reached, audio.songTime);
                    if (!liveFailed && !endSet) {
                        try {
                            if (live == null) {
                                live = LiveAppender.TryAttach();
                                if (live != null) live.SetEnd(audio.songEndTime + 1f);
                                else if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("replayer internals not found");
                            }
                            if (live != null) {
                                BeatLeader.Models.Replay.Replay added = null;
                                lock (client.Gate) {
                                    ended = play.Ended;
                                    feed.Take(poses, notes);
                                    if (poses.Count > 0 || notes.Count > 0) added = Converter.Convert(play, poses, notes, name);
                                }
                                if (added != null) live.Append(added);
                                if (poses.Count > 0) lastData = Time.realtimeSinceStartup;
                                end = feed.Latest;
                                // 通信が途切れたまま90秒たったら、受け取れた所で終わる
                                if (ended || Time.realtimeSinceStartup - lastData > 90f) {
                                    ended = true;
                                    endSet = true;
                                    live.SetEnd(end);
                                }

                                bool playing = audio.state.ToString() == "Playing"; // 列挙型の場所がゲームの版で違う
                                if (playing) pausedByUs = false;
                                // 開くのが遅れて相手から離れすぎていたら、一度だけ先へ進める
                                if (playing && !caughtUp) {
                                    caughtUp = true;
                                    if (!ended && end - audio.songTime > resume + 1f) live.Seek(end - resume);
                                }
                                // 受信が追いつかないときは止めて、遅れ分がたまったら再開する
                                if (playing && !ended && audio.songTime > end - pauseAt) {
                                    audio.Pause();
                                    pausedByUs = true;
                                } else if (pausedByUs && (ended || end - audio.songTime >= resume)) {
                                    audio.Resume();
                                    pausedByUs = false;
                                }
                            }
                        } catch (Exception ex) {
                            // このBeatLeaderでは継ぎ足せないので、以後は曲が終わってから再生する
                            Plugin.Log.Error(ex);
                            liveFailed = _afterSongOnly = true;
                            SetStatus("Live mode failed - playing after each song");
                        }
                    }
                }
                yield return null;
            }
            Restore();
            if (generation == _generation) {
                lock (client.Gate) ended = ended || play.Ended;
                // 自分で抜けたら観戦終了
                if (!liveFailed && (!ended || reached < end - 3f)) StopFollowing();
                else if (!liveFailed) SetStatus("Waiting for " + Name(play.PlayerId) + "'s next song");
            }
            _busy = false;

            void Restore() {
                ReplayerLauncher.ReplayWasFinishedEvent -= onFinished;
                settings.ExitReplayAutomatically = exitSetting;
            }
        }

        private void Fail(string message, Exception ex) {
            if (ex != null) Plugin.Log.Error(ex);
            SetStatus(message);
            _busy = false;
        }

        private void OnDestroy() {
            ChatSender.ServerError -= OnChatError;
            _client?.Dispose();
        }
    }
}

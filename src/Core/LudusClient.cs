using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace SSSpectator.Core {
    // 観戦専用の接続。ログイン情報は使わず、何も配信しない
    public sealed class LudusClient : IDisposable {
        public const string DefaultUrl = "wss://ludus-1.scoresaber.com/v1/connect";
        private const int ClientTypeSpectator = 2;
        private const int RoomContextPublicPresence = 2;
        private const int MaxMessageBytes = 16 * 1024 * 1024;

        private readonly string _url;
        private readonly string _version;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private readonly object _gate = new object();
        private ClientWebSocket _socket;
        private string _connectionId = "";
        private string _nextUrl;
        private string _followPlayerId;
        private ulong _sequence, _lastReceived;
        private int _heartbeatMs = 10000;
        private volatile bool _switching; // 相手の切り替えで意図的に切った

        private readonly Dictionary<string, LivePlayer> _players = new Dictionary<string, LivePlayer>();
        public PlayAssembler Plays { get; } = new PlayAssembler();
        // Playの中身は受信スレッドが書くので、読むときはこれをロックする
        public object Gate => _gate;
        public event Action<List<LivePlayer>> PlayersChanged;
        public event Action<string> Status;
        // 第1引数は部屋の持ち主のプレイヤーID
        public event Action<string, ChatEntry> ChatReceived;

        public LudusClient(string version, string url = DefaultUrl) { _version = version; _url = url; }

        public void Start() => Task.Run(RunAsync);

        public void Follow(string playerId) {
            lock (_gate) {
                _followPlayerId = playerId;
                _switching = true;
                Plays.Reset();
            }
            // 前の相手の配信を確実に止めるため、つなぎ直す
            try { _socket?.Abort(); } catch (ObjectDisposedException) { }
        }

        public void Dispose() {
            _cancel.Cancel();
            try { _socket?.Abort(); } catch (ObjectDisposedException) { }
        }

        private async Task RunAsync() {
            int delay = 500;
            while (!_cancel.IsCancellationRequested) {
                string url = _nextUrl ?? _url;
                _nextUrl = null;
                using (var socket = new ClientWebSocket())
                using (var session = CancellationTokenSource.CreateLinkedTokenSource(_cancel.Token)) {
                    _socket = socket;
                    _connectionId = "";
                    _sequence = 0;
                    _lastReceived = 0;
                    try {
                        if (!_switching) Status?.Invoke("Connecting...");
                        _switching = false;
                        await socket.ConnectAsync(new Uri(url), session.Token).ConfigureAwait(false);
                        await SendAsync(socket, 10, new ProtoWriter()
                            .U(7, ClientTypeSpectator).S(9, _version).U(12, RoomContextPublicPresence).U(13, 1)).ConfigureAwait(false);
                        var heartbeat = HeartbeatAsync(socket, session.Token);
                        var buffer = new byte[64 * 1024];
                        var message = new MemoryStream();
                        while (socket.State == WebSocketState.Open) {
                            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), session.Token).ConfigureAwait(false);
                            if (result.MessageType == WebSocketMessageType.Close) break;
                            if (message.Length + result.Count > MaxMessageBytes) throw new InvalidDataException("message too large");
                            message.Write(buffer, 0, result.Count);
                            if (!result.EndOfMessage) continue;
                            var bytes = message.ToArray();
                            message.SetLength(0);
                            delay = 500;
                            await HandleAsync(socket, bytes).ConfigureAwait(false);
                        }
                        if (socket.CloseStatusDescription != null) Status?.Invoke("Closed: " + socket.CloseStatusDescription);
                    } catch (Exception ex) {
                        if (!_cancel.IsCancellationRequested && !_switching) Status?.Invoke("Disconnected: " + ex.Message);
                    } finally {
                        session.Cancel();
                    }
                }
                try { await Task.Delay(delay, _cancel.Token).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
                delay = Math.Min(delay * 2, 10000);
            }
        }

        private async Task HeartbeatAsync(ClientWebSocket socket, CancellationToken token) {
            try {
                while (!token.IsCancellationRequested) {
                    await Task.Delay(Math.Max(1000, _heartbeatMs), token).ConfigureAwait(false);
                    await SendAsync(socket, 12, new ProtoWriter().U(1, _lastReceived)).ConfigureAwait(false);
                }
            } catch (Exception) {
                // 切断は受信側で処理する
            }
        }

        private async Task SendAsync(ClientWebSocket socket, int bodyField, ProtoWriter body) {
            await _sendLock.WaitAsync(_cancel.Token).ConfigureAwait(false);
            try {
                var envelope = new ProtoWriter()
                    .U(1, 1).S(2, Guid.NewGuid().ToString("N")).S(3, _connectionId).U(4, ++_sequence)
                    .U(5, (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).M(bodyField, body);
                await socket.SendAsync(new ArraySegment<byte>(envelope.ToArray()), WebSocketMessageType.Binary, true, _cancel.Token).ConfigureAwait(false);
            } finally {
                _sendLock.Release();
            }
        }

        private async Task HandleAsync(ClientWebSocket socket, byte[] bytes) {
            var r = new ProtoReader(bytes);
            while (r.Next()) {
                switch (r.Field) {
                    case 4: _lastReceived = Math.Max(_lastReceived, r.U()); break;
                    case 11:
                        var accepted = r.M();
                        while (accepted.Next()) {
                            if (accepted.Field == 1) _connectionId = accepted.S();
                            else if (accepted.Field == 4) _heartbeatMs = accepted.I();
                            else accepted.Skip();
                        }
                        Status?.Invoke("Connected");
                        string follow = _followPlayerId;
                        if (follow != null) {
                            await SendAsync(socket, 23, new ProtoWriter().S(1, "player:" + follow)).ConfigureAwait(false);
                        }
                        break;
                    case 14:
                        var error = r.M();
                        while (error.Next()) {
                            if (error.Field == 2) Status?.Invoke("Server: " + error.S());
                            else error.Skip();
                        }
                        break;
                    case 15:
                        var reconnect = r.M();
                        while (reconnect.Next()) {
                            if (reconnect.Field == 1) {
                                var next = reconnect.S();
                                // 接続先の変更はScoreSaberのサーバーに限る
                                if (Uri.TryCreate(next, UriKind.Absolute, out var u) && u.Scheme == "wss" && u.Host.EndsWith(".scoresaber.com")) _nextUrl = next;
                            } else reconnect.Skip();
                        }
                        socket.Abort();
                        return;
                    case 40:
                        var packet = r.M();
                        lock (_gate) Plays.Packet(packet);
                        break;
                    case 61: ReadRooms(r.M()); break;
                    case 71: ReadChat(r.M()); break;
                    case 72:
                        var snapshot = r.M();
                        while (snapshot.Next()) {
                            if (snapshot.Field == 3) ReadChat(snapshot.M());
                            else snapshot.Skip();
                        }
                        break;
                    case 62: ReadStreamSnapshot(r.M()); break;
                    default: r.Skip(); break;
                }
            }
        }

        private void ReadChat(ProtoReader r) {
            var entry = new ChatEntry();
            string matchId = "";
            while (r.Next()) {
                switch (r.Field) {
                    case 1: entry.Id = r.S(); break;
                    case 3: matchId = r.S(); break;
                    case 6: entry.PlayerId = r.S(); break;
                    case 7: entry.Name = r.S(); break;
                    case 10: entry.Text = r.S(); break;
                    case 11: entry.TimeMs = (long)r.U(); break;
                    default: r.Skip(); break;
                }
            }
            string follow = _followPlayerId;
            if (follow != null && matchId == "player:" + follow) ChatReceived?.Invoke(follow, entry);
        }

        private void ReadRooms(ProtoReader r) {
            _players.Clear();
            while (r.Next()) {
                if (r.Field == 1) ReadRoom(r.M());
                else r.Skip();
            }
            Publish();
        }

        private void ReadStreamSnapshot(ProtoReader r) {
            bool any = false;
            while (r.Next()) {
                if (r.Field != 4) { r.Skip(); continue; }
                var room = r.M();
                while (room.Next()) {
                    if (room.Field == 1) { ReadRoom(room.M()); any = true; }
                    else if (room.Field == 3) { var p = room.M(); lock (_gate) Plays.Packet(p); }
                    else room.Skip();
                }
            }
            if (any) Publish();
        }

        private void ReadRoom(ProtoReader r) {
            string matchId = "", song = "";
            bool loaded = false;
            var ids = new List<string>();
            var playing = new HashSet<string>();
            while (r.Next()) {
                switch (r.Field) {
                    case 1: matchId = r.S(); break;
                    case 3: loaded = r.B(); break;
                    case 5: song = r.S(); break;
                    case 6: ids.Add(r.S()); break;
                    case 7:
                        var state = r.M();
                        string id = "";
                        int play = 0;
                        while (state.Next()) {
                            if (state.Field == 1) id = state.S();
                            else if (state.Field == 2) play = state.I();
                            else state.Skip();
                        }
                        if (play == 2 || play == 3) playing.Add(id);
                        break;
                    default: r.Skip(); break;
                }
            }
            if (!matchId.StartsWith("player:", StringComparison.Ordinal)) return;
            string owner = matchId.Substring("player:".Length);
            if (!ids.Contains(owner)) { _players.Remove(owner); return; }
            _players[owner] = new LivePlayer { PlayerId = owner, Playing = loaded || playing.Contains(owner), SongName = song };
        }

        private void Publish() => PlayersChanged?.Invoke(new List<LivePlayer>(_players.Values));
    }
}

using SSSpectator.Core;
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SSSpectator {
    // チャットの書き込みにはログインが要る。ログイン情報は読み出さず、
    // 導入済みのScoreSaber modの接続に送信を任せる
    internal static class ChatSender {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const string ServiceType = "ScoreSaber.Features.Live.Ludus.Services.LudusSessionService";

        private static string _followed;
        private static string _room; // 入ったままの部屋 // 接続IDと部屋。つなぎ直したら入り直す
        private static object _service;
        private static Action<string> _listener;
        public static event Action<string> ServerError;

        // 観戦者がWebで相手を開くのと同じ「部屋を見る」要求
        private static void Follow(object outgoing, string connectionId, string matchId) => Room(outgoing, connectionId, 23, matchId);

        private static void Room(object outgoing, string connectionId, int request, string matchId) {
            var type = outgoing.GetType();
            var sequence = (ulong)type.GetMethod("NextSequence", Any).Invoke(outgoing, null);
            var time = (long)type.GetMethod("NowUnixMs", Any).Invoke(outgoing, null);
            var envelope = new ProtoWriter().U(1, 1).S(2, Guid.NewGuid().ToString("N")).S(3, connectionId)
                .U(4, sequence).U(5, (ulong)time).M(request, new ProtoWriter().S(1, matchId));
            ((Action<byte[]>)type.GetField("_send", Any).GetValue(outgoing))(envelope.ToArray());
        }

        private static void Listen(Type type, object service) {
            if (ReferenceEquals(_service, service)) return;
            var added = type.GetEvent("StatusChanged", Any)?.GetAddMethod(true);
            if (added == null) return;
            _listener = status => {
                if (status != null && status.StartsWith("Ludus error", StringComparison.Ordinal)) ServerError?.Invoke(status);
            };
            added.Invoke(service, new object[] { _listener });
            _service = service;
        }

        // 観戦をやめたら部屋から出る。入ったままだとScoreSaber modに相手のプレイが届き続ける
        public static void Leave() {
            if (_room == null) return;
            var room = _room;
            var followed = _followed;
            _room = _followed = null;
            try {
                var service = Find(out var type);
                if (service == null) return;
                var connectionId = (string)type.GetField("_connectionId", Any).GetValue(service);
                if (followed != connectionId + room) return; // つなぎ直していれば、もう入っていない
                Room(type.GetField("_outgoing", Any).GetValue(service), connectionId, 22, room);
            } catch (Exception ex) {
                Plugin.Log.Debug(ex.Message);
            }
        }

        private static object Find(out Type type) {
            var found = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(ServiceType)).FirstOrDefault(t => t != null);
            type = found;
            if (found == null) return null;
            foreach (var context in Resources.FindObjectsOfTypeAll<Zenject.SceneContext>()) {
                var service = context.Container?.TryResolve(found);
                if (service != null) return service;
            }
            return null;
        }

        // 取れなければ空
        public static string LocalPlayerId() {
            try {
                var service = Find(out var type);
                return service == null ? "" : type.GetProperty("LocalPlayerId", Any)?.GetValue(service) as string ?? "";
            } catch (Exception ex) {
                Plugin.Log.Debug(ex.Message);
                return "";
            }
        }

        // 送り出せたらnull、だめなら理由
        public static string Send(string matchId, string text, Func<string, string> lookup, out string localPlayerId) {
            localPlayerId = "";
            try {
                var service = Find(out var type);
                if (type == null) return "ScoreSaber mod is not installed";
                if (service == null) return "ScoreSaber live service not found";
                if (!(bool)type.GetProperty("IsConnectedToLudus", Any).GetValue(service)) return "ScoreSaber is not connected";
                localPlayerId = (string)type.GetProperty("LocalPlayerId", Any).GetValue(service);
                var connectionId = (string)type.GetField("_connectionId", Any).GetValue(service);
                var name = (string)type.GetMethod("LocalPlayerDisplayName", Any).Invoke(service, null);
                // 自分の名前が取れていなければ、プロフィールの名前で送る
                if (ChatLog.IsPlaceholder(name)) {
                    var found = lookup(localPlayerId);
                    if (!string.IsNullOrEmpty(found) && found != localPlayerId) name = found;
                }
                var outgoing = type.GetField("_outgoing", Any).GetValue(service);
                Listen(type, service);
                if (matchId != "player:" + localPlayerId && _followed != connectionId + matchId) {
                    Follow(outgoing, connectionId, matchId);
                    _followed = connectionId + matchId;
                    _room = matchId;
                }
                outgoing.GetType().GetMethod("ChatMessage", Any).Invoke(outgoing, new object[] { matchId, text, name, connectionId });
                return null;
            } catch (Exception ex) {
                Plugin.Log.Error(ex);
                return "This ScoreSaber version is not supported";
            }
        }
    }
}

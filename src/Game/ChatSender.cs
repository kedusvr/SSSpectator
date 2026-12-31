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

        private static string _followed; // 接続IDと部屋。つなぎ直したら入り直す
        private static object _service;
        private static Action<string> _listener;
        public static event Action<string> ServerError;

        // 観戦者がWebで相手を開くのと同じ「部屋を見る」要求
        private static void Follow(object outgoing, string connectionId, string matchId) {
            var type = outgoing.GetType();
            var sequence = (ulong)type.GetMethod("NextSequence", Any).Invoke(outgoing, null);
            var time = (long)type.GetMethod("NowUnixMs", Any).Invoke(outgoing, null);
            var envelope = new ProtoWriter().U(1, 1).S(2, Guid.NewGuid().ToString("N")).S(3, connectionId)
                .U(4, sequence).U(5, (ulong)time).M(23, new ProtoWriter().S(1, matchId));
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

        // 送り出せたらnull、だめなら理由
        public static string Send(string matchId, string text, out string localPlayerId) {
            localPlayerId = "";
            try {
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(ServiceType)).FirstOrDefault(t => t != null);
                if (type == null) return "ScoreSaber mod is not installed";
                object service = null;
                foreach (var context in Resources.FindObjectsOfTypeAll<Zenject.SceneContext>()) {
                    service = context.Container?.TryResolve(type);
                    if (service != null) break;
                }
                if (service == null) return "ScoreSaber live service not found";
                if (!(bool)type.GetProperty("IsConnectedToLudus", Any).GetValue(service)) return "ScoreSaber is not connected";
                localPlayerId = (string)type.GetProperty("LocalPlayerId", Any).GetValue(service);
                var connectionId = (string)type.GetField("_connectionId", Any).GetValue(service);
                var name = (string)type.GetMethod("LocalPlayerDisplayName", Any).Invoke(service, null);
                var outgoing = type.GetField("_outgoing", Any).GetValue(service);
                Listen(type, service);
                if (matchId != "player:" + localPlayerId && _followed != connectionId + matchId) {
                    Follow(outgoing, connectionId, matchId);
                    _followed = connectionId + matchId;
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

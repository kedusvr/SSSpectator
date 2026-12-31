using BeatLeader;
using BeatLeader.Models.AbstractReplay;
using BeatLeader.Replayer;
using BeatLeader.Utils;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using BLReplay = BeatLeader.Models.Replay;

namespace SSSpectator {
    // 再生中のBeatLeaderに、後から届いたデータを継ぎ足す。
    // BeatLeaderは開始時にデータをコピーするため、内部の非公開フィールドを直接さわる
    internal sealed class LiveAppender {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private LinkedList<PlayerMovementFrame> _frames;
        private object _noteProcessor, _scoreProcessor, _scoreOwner;
        private MethodInfo _calculateScores, _rewind;
        private UnityEngine.Object _time;
        private FieldInfo _endTime, _reachedEnd;
        private int _totalScore;

        // 再生画面の準備ができていなければnull。BeatLeader側の作りが違う場合は例外
        public static LiveAppender TryAttach() {
            var assembly = typeof(ReplayerLauncher).Assembly;
            var manager = Find(assembly, "BeatLeader.Replayer.Emulation.VirtualPlayersManager");
            var time = Find(assembly, "BeatLeader.Replayer.ReplayTimeController");
            if (manager == null || time == null) return null;

            var players = (IEnumerable)manager.GetType().GetProperty("Players", Any).GetValue(manager);
            var player = players?.Cast<object>().FirstOrDefault();
            if (player == null) return null;

            var a = new LiveAppender { _time = time };
            a._frames = (LinkedList<PlayerMovementFrame>)Get(player, "_frames");
            var beatmapOwner = Get(player, "_beatmapEventsProcessor");
            a._scoreOwner = Get(player, "_scoreEventsProcessor");
            if (a._frames == null || beatmapOwner == null || a._scoreOwner == null) return null;
            a._noteProcessor = Get(beatmapOwner, "_noteEventsProcessor");
            a._scoreProcessor = Get(a._scoreOwner, "_eventsProcessor");
            if (a._noteProcessor == null || a._scoreProcessor == null) return null;

            a._calculateScores = a._scoreOwner.GetType().GetMethod("CalculateScoreEvents", Any)
                ?? throw new MissingMethodException("CalculateScoreEvents");
            a._endTime = Field(time.GetType(), "_replayEndTime");
            a._reachedEnd = Field(time.GetType(), "_songReachedReplayEnd");
            a._rewind = time.GetType().GetMethod("Rewind", Any, null, new[] { typeof(float), typeof(bool) }, null)
                ?? throw new MissingMethodException("Rewind");

            var scores = (LinkedList<ScoreEvent>)Get(a._scoreProcessor, "_events");
            foreach (var s in scores) a._totalScore = Math.Max(a._totalScore, s.score);
            return a;
        }

        public void Append(BLReplay.Replay added) {
            var converted = ReplayDataUtils.ConvertToAbstractReplay(added, null, null, false);
            foreach (var frame in converted.PlayerMovementFrames) _frames.AddLast(frame);
            if (converted.NoteEvents.Count == 0) return;

            Enqueue(_noteProcessor, converted.NoteEvents);
            // 追加分だけの点数を計算し、これまでの合計を足す(コンボ倍率は引き継がれる)
            var scores = (ScoreEvent[])_calculateScores.Invoke(_scoreOwner, new object[] { converted });
            var shifted = scores.Where(s => s.score > 0 || s.time > 0)
                .Select(s => new ScoreEvent(s.score + _totalScore, s.time)).ToList();
            if (shifted.Count == 0) return;
            _totalScore = shifted[shifted.Count - 1].score;
            Enqueue(_scoreProcessor, shifted);
        }

        // 再生の終了位置。受信中は曲の終わりより後にしておく
        public void SetEnd(float time) {
            _endTime.SetValue(_time, time);
            _reachedEnd.SetValue(_time, false);
        }

        public void Seek(float time) => _rewind.Invoke(_time, new object[] { time, true });

        private static void Enqueue<T>(object processor, IEnumerable<T> items) where T : struct {
            var list = (LinkedList<T>)Get(processor, "_events");
            var current = Field(processor.GetType(), "_currentEvent");
            foreach (var item in items) {
                var node = list.AddLast(item);
                // 全部処理し終わっていた場合は、追加した分から再開する
                if (current.GetValue(processor) == null) current.SetValue(processor, node);
            }
        }

        private static UnityEngine.Object Find(Assembly assembly, string name) {
            var type = assembly.GetType(name) ?? throw new TypeLoadException(name);
            return Resources.FindObjectsOfTypeAll(type).FirstOrDefault(o => o is Behaviour b && b.isActiveAndEnabled);
        }

        private static FieldInfo Field(Type type, string name) {
            for (var t = type; t != null; t = t.BaseType) {
                var field = t.GetField(name, Any | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            throw new MissingFieldException(type.Name, name);
        }

        private static object Get(object target, string name) => Field(target.GetType(), name).GetValue(target);
    }
}

using System.Collections.Generic;

namespace SSSpectator.Core {
    // 受信中のプレイから、再生へ渡せるようになった分だけを取り出す
    public sealed class LiveFeed {
        // ノーツの判定は少し遅れて届くので、順番が崩れないように待つ秒数
        private readonly float _holdback;
        private readonly Play _play;
        private readonly HashSet<Note> _sent = new HashSet<Note>();
        private float _lastPose = float.MinValue;

        public LiveFeed(Play play, float holdback = 2f) { _play = play; _holdback = holdback; }

        public float Latest { get; private set; }

        // 呼び出し側でLudusClient.Gateをロックすること
        public void Take(List<PoseFrame> poses, List<Note> notes) {
            poses.Clear();
            notes.Clear();
            foreach (var p in _play.Poses) if (p.Time > _lastPose) poses.Add(p);
            poses.Sort((a, b) => a.Time.CompareTo(b.Time));
            if (poses.Count > 0) _lastPose = Latest = poses[poses.Count - 1].Time;

            float limit = _play.Ended ? float.MaxValue : Latest - _holdback;
            foreach (var n in _play.Notes) if (n.EventTime <= limit && _sent.Add(n)) notes.Add(n);
            notes.Sort((a, b) => a.EventTime.CompareTo(b.EventTime));
        }
    }
}

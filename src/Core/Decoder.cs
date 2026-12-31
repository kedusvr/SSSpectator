using System;
using System.Collections.Generic;

namespace SSSpectator.Core {
    // 受信した配信パケットをプレイ単位に組み立てる
    public sealed class PlayAssembler {
        private Play _current;
        private readonly HashSet<ulong> _seen = new HashSet<ulong>();
        private readonly HashSet<string> _finished = new HashSet<string>();

        public event Action<Play> Started;
        public event Action<Play> Finished;
        public Play Current => _current;

        public void Reset() { _current = null; _seen.Clear(); _finished.Clear(); }

        public void Packet(ProtoReader r) {
            string streamId = "", playerId = "";
            ProtoReader start = null, chunk = null, end = null;
            bool failed = false;
            while (r.Next()) {
                switch (r.Field) {
                    case 1: streamId = r.S(); break;
                    case 3: playerId = r.S(); break;
                    case 10: start = r.M(); break;
                    case 11: chunk = r.M(); break;
                    case 13: end = r.M(); break;
                    case 14: failed = true; r.Skip(); break;
                    default: r.Skip(); break;
                }
            }
            if (streamId.Length == 0 || _finished.Contains(streamId)) return;

            if (start != null && (_current == null || _current.StreamId != streamId)) {
                if (_current != null) Finish(4);
                _current = new Play { StreamId = streamId, PlayerId = playerId };
                _seen.Clear();
                ReadStart(start, _current);
                Started?.Invoke(_current);
            }
            if (_current == null || _current.StreamId != streamId) return;
            if (chunk != null) ReadChunk(chunk, _current);
            if (end != null) ReadEnd(end);
            else if (failed) Finish(4);
        }

        // 接続が切れたときなどに、受け取れた分だけで確定する
        public void Flush() { if (_current != null) Finish(4); }

        private void Finish(int completion) {
            Play p = _current;
            _current = null;
            p.Ended = true;
            p.Completion = completion;
            _finished.Add(p.StreamId);
            p.Poses.Sort((a, b) => a.Time.CompareTo(b.Time));
            p.Notes.Sort((a, b) => a.EventTime.CompareTo(b.EventTime));
            Finished?.Invoke(p);
        }

        private static void ReadStart(ProtoReader r, Play p) {
            while (r.Next()) {
                switch (r.Field) {
                    case 3: ReadBeatmap(r.M(), p); break;
                    case 9: p.StartUnixMs = (long)r.U(); break;
                    case 13: ReadMetadata(r.M(), p); break;
                    default: r.Skip(); break;
                }
            }
        }

        private static void ReadBeatmap(ProtoReader r, Play p) {
            while (r.Next()) {
                switch (r.Field) {
                    case 1: p.MapHash = r.S(); break;
                    case 3: p.Difficulty = r.I(); break;
                    case 5: p.Characteristic = r.S(); break;
                    default: r.Skip(); break;
                }
            }
        }

        private static void ReadMetadata(ProtoReader r, Play p) {
            var mods = new List<string>();
            while (r.Next()) {
                switch (r.Field) {
                    case 5: p.Environment = r.S(); break;
                    case 6: mods.Add(r.S()); break;
                    case 8: p.LeftHanded = r.B(); break;
                    case 9: p.InitialHeight = r.F(); break;
                    case 13: p.GameVersion = r.S(); break;
                    case 16: p.SongSpeed = r.F(); break;
                    case 17: p.JumpDistance = r.F(); break;
                    default: r.Skip(); break;
                }
            }
            p.Modifiers = mods;
        }

        private void ReadChunk(ProtoReader r, Play p) {
            ulong sequence = 0;
            ProtoReader events = null;
            while (r.Next()) {
                switch (r.Field) {
                    case 1:
                        var c = r.M();
                        while (c.Next()) { if (c.Field == 1) sequence = c.U(); else c.Skip(); }
                        break;
                    case 2: events = r.M(); break;
                    default: r.Skip(); break;
                }
            }
            // 追いつき配信と通常配信で同じ塊が重複して届くことがある
            if (events == null || (sequence != 0 && !_seen.Add(sequence))) return;
            while (events.Next()) {
                switch (events.Field) {
                    case 1: p.Poses.Add(ReadFrame(events.M())); break;
                    case 2: p.Heights.Add(ReadHeight(events.M())); break;
                    case 3: p.Notes.Add(ReadNote(events.M())); break;
                    case 4: ReadScore(events.M(), p); break;
                    default: events.Skip(); break;
                }
            }
        }

        private void ReadEnd(ProtoReader r) {
            int completion = 0;
            while (r.Next()) {
                if (r.Field == 2) completion = r.I();
                else r.Skip();
            }
            Finish(completion);
        }

        private static void ReadScore(ProtoReader r, Play p) {
            while (r.Next()) { if (r.Field == 1) p.Score = r.I(); else r.Skip(); }
        }

        private static HeightChange ReadHeight(ProtoReader r) {
            var h = new HeightChange();
            while (r.Next()) {
                if (r.Field == 1) h.Height = r.F();
                else if (r.Field == 2) h.Time = r.F();
                else r.Skip();
            }
            return h;
        }

        private static PoseFrame ReadFrame(ProtoReader r) {
            var f = new PoseFrame();
            while (r.Next()) {
                switch (r.Field) {
                    case 1: f.Head = ReadPose(r.M()); break;
                    case 2: f.Left = ReadPose(r.M()); break;
                    case 3: f.Right = ReadPose(r.M()); break;
                    case 4: f.Fps = r.I(); break;
                    case 5: f.Time = r.F(); break;
                    default: r.Skip(); break;
                }
            }
            return f;
        }

        private static Pose ReadPose(ProtoReader r) {
            var p = new Pose();
            while (r.Next()) {
                if (r.Field == 1) p.Pos = ReadVec(r.M());
                else if (r.Field == 2) p.Rot = ReadQuat(r.M());
                else r.Skip();
            }
            return p;
        }

        private static Vec3 ReadVec(ProtoReader r) {
            var v = new Vec3();
            while (r.Next()) {
                if (r.Field == 1) v.X = r.F();
                else if (r.Field == 2) v.Y = r.F();
                else if (r.Field == 3) v.Z = r.F();
                else r.Skip();
            }
            return v;
        }

        private static Quat ReadQuat(ProtoReader r) {
            var q = new Quat();
            while (r.Next()) {
                if (r.Field == 1) q.X = r.F();
                else if (r.Field == 2) q.Y = r.F();
                else if (r.Field == 3) q.Z = r.F();
                else if (r.Field == 4) q.W = r.F();
                else r.Skip();
            }
            return q;
        }

        private static Note ReadNote(ProtoReader r) {
            var n = new Note();
            while (r.Next()) {
                switch (r.Field) {
                    case 1:
                        var id = r.M();
                        while (id.Next()) {
                            switch (id.Field) {
                                case 1: n.NoteTime = id.F(); break;
                                case 2: n.LineLayer = id.I(); break;
                                case 3: n.LineIndex = id.I(); break;
                                case 4: n.ColorType = id.I(); break;
                                case 5: n.CutDirection = id.I(); break;
                                case 7: n.ScoringType = id.I(); break;
                                default: id.Skip(); break;
                            }
                        }
                        break;
                    case 2: n.EventType = r.I(); break;
                    case 3: n.CutPoint = ReadVec(r.M()); break;
                    case 4: n.CutNormal = ReadVec(r.M()); break;
                    case 5: n.SaberDirection = ReadVec(r.M()); break;
                    case 6: n.SaberType = r.I(); break;
                    case 7: n.DirectionOk = r.B(); break;
                    case 8: n.SaberSpeed = r.F(); break;
                    case 9: n.CutAngle = r.F(); break;
                    case 10: n.CutDistanceToCenter = r.F(); break;
                    case 11: n.CutDirectionDeviation = r.F(); break;
                    case 12: n.BeforeCutRating = r.F(); break;
                    case 13: n.AfterCutRating = r.F(); break;
                    case 14: n.EventTime = r.F(); break;
                    case 17: n.TimeDeviation = r.F(); break;
                    default: r.Skip(); break;
                }
            }
            return n;
        }
    }
}

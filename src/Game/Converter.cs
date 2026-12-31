using SSSpectator.Core;
using System.Collections.Generic;
using BLReplay = BeatLeader.Models.Replay;

namespace SSSpectator {
    // ScoreSaberの配信データをBeatLeaderのリプレイ形式に変換する
    internal static class Converter {
        public static BLReplay.Replay Convert(Play p, List<PoseFrame> poses, List<Note> notes, string playerName) {
            var replay = new BLReplay.Replay();
            float first = p.Poses.Count > 0 ? p.Poses[0].Time : 0f;
            // 曲の途中から受信した場合は、その位置から再生する
            bool partial = first > 3f;
            long unix = (p.StartUnixMs > 0 ? p.StartUnixMs : System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) / 1000;

            var i = replay.info;
            i.version = "0.9.0";
            i.gameVersion = p.GameVersion ?? "";
            i.timestamp = unix.ToString();
            i.playerID = p.PlayerId;
            i.playerName = playerName;
            i.platform = "steam";
            i.trackingSytem = "";
            i.hmd = "";
            i.controller = "";
            i.hash = p.MapHash.ToUpperInvariant();
            i.songName = "";
            i.mapper = "";
            i.difficulty = DifficultyName(p.Difficulty);
            i.score = p.Score;
            i.mode = p.Characteristic;
            i.environment = p.Environment ?? "";
            i.modifiers = string.Join(",", p.Modifiers);
            i.jumpDistance = p.JumpDistance;
            i.leftHanded = p.LeftHanded;
            i.height = p.InitialHeight;
            i.startTime = partial ? first : 0f;
            i.speed = partial ? (p.SongSpeed > 0f ? p.SongSpeed : 1f) : 0f;
            i.failTime = 0f; // 0以外にすると再生終了時に自動で戻らないため

            foreach (var f in poses) {
                replay.frames.Add(new BLReplay.Frame {
                    time = f.Time, fps = f.Fps,
                    head = Transform(f.Head), leftHand = Transform(f.Left), rightHand = Transform(f.Right)
                });
            }
            foreach (var h in p.Heights) {
                replay.heights.Add(new BLReplay.AutomaticHeight { height = h.Height, time = h.Time });
            }
            foreach (var n in notes) {
                if (n.EventType < 1 || n.EventType > 4) continue;
                var type = (BLReplay.NoteEventType)(n.EventType - 1);
                var note = new BLReplay.NoteEvent {
                    noteID = (n.ScoringType + 2) * 10000 + n.LineIndex * 1000 + n.LineLayer * 100 + n.ColorType * 10 + n.CutDirection,
                    eventTime = n.EventTime,
                    spawnTime = n.NoteTime,
                    eventType = type
                };
                if (type == BLReplay.NoteEventType.good || type == BLReplay.NoteEventType.bad) {
                    note.noteCutInfo = new BLReplay.NoteCutInfo {
                        speedOK = n.SaberSpeed > 2f,
                        directionOK = n.DirectionOk,
                        saberTypeOK = n.SaberType == n.ColorType,
                        wasCutTooSoon = false,
                        saberSpeed = n.SaberSpeed,
                        saberDir = Vector(n.SaberDirection),
                        saberType = n.SaberType,
                        timeDeviation = n.TimeDeviation,
                        cutDirDeviation = n.CutDirectionDeviation,
                        cutPoint = Vector(n.CutPoint),
                        cutNormal = Vector(n.CutNormal),
                        cutDistanceToCenter = n.CutDistanceToCenter,
                        cutAngle = n.CutAngle,
                        beforeCutRating = n.BeforeCutRating,
                        afterCutRating = n.AfterCutRating
                    };
                }
                replay.notes.Add(note);
            }
            return replay;
        }

        private static BLReplay.Vector3 Vector(Vec3 v) => new BLReplay.Vector3(v.X, v.Y, v.Z);

        private static BLReplay.Transform Transform(Pose p) => new BLReplay.Transform(
            Vector(p.Pos), new BLReplay.Quaternion(p.Rot.X, p.Rot.Y, p.Rot.Z, p.Rot.W));

        private static string DifficultyName(int d) {
            switch (d) {
                case 1: return "Easy";
                case 3: return "Normal";
                case 5: return "Hard";
                case 7: return "Expert";
                default: return "ExpertPlus";
            }
        }
    }
}

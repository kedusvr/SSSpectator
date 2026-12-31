using System.Collections.Generic;

namespace SSSpectator.Core {
    public struct Vec3 { public float X, Y, Z; }
    public struct Quat { public float X, Y, Z, W; }
    public struct Pose { public Vec3 Pos; public Quat Rot; }
    public sealed class PoseFrame { public Pose Head, Left, Right; public int Fps; public float Time; }
    public sealed class HeightChange { public float Height, Time; }

    public sealed class Note {
        public float NoteTime, EventTime;
        public int LineLayer, LineIndex, ColorType, CutDirection, ScoringType;
        public int EventType; // 1=good 2=bad 3=miss 4=bomb
        public Vec3 CutPoint, CutNormal, SaberDirection;
        public int SaberType;
        public bool DirectionOk;
        public float SaberSpeed, CutAngle, CutDistanceToCenter, CutDirectionDeviation;
        public float BeforeCutRating, AfterCutRating, TimeDeviation;
    }

    // 1回のプレイ分
    public sealed class Play {
        public string StreamId = "";
        public string PlayerId = "";
        public string MapHash = "";
        public int Difficulty;
        public string Characteristic = "Standard";
        public string Environment = "";
        public List<string> Modifiers = new List<string>();
        public bool LeftHanded;
        public float InitialHeight, JumpDistance, SongSpeed = 1f;
        public string GameVersion = "";
        public long StartUnixMs;
        public int Score;
        public int Completion; // 0=不明 1=クリア 2=失敗 3=中断 4=打ち切り
        public bool Ended;
        public List<PoseFrame> Poses = new List<PoseFrame>();
        public List<HeightChange> Heights = new List<HeightChange>();
        public List<Note> Notes = new List<Note>();

        public float Duration => Poses.Count < 2 ? 0f : Poses[Poses.Count - 1].Time - Poses[0].Time;
    }

    public sealed class LivePlayer {
        public string PlayerId = "";
        public bool Playing;
        public string SongName = "";
    }
}

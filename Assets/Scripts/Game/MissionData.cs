using System;
using Unity.Netcode;
using UnityEngine;

public enum MissionType : byte { Deliver, Return }

// One job on the controller's computer.
public struct MissionData : INetworkSerializable, IEquatable<MissionData>
{
    public int Id;
    public MissionType Type;
    public short House;
    public byte Small, Medium, Large;   // packages asked for (Deliver) or to pick up (Return)
    public float Distance;              // metres
    public byte Difficulty;             // 1 easy, 2 medium, 3 hard
    public float TimeLimit;             // seconds
    public int Reward;

    public int PackageCount => Small + Medium + Large;

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Id);
        s.SerializeValue(ref Type);
        s.SerializeValue(ref House);
        s.SerializeValue(ref Small);
        s.SerializeValue(ref Medium);
        s.SerializeValue(ref Large);
        s.SerializeValue(ref Distance);
        s.SerializeValue(ref Difficulty);
        s.SerializeValue(ref TimeLimit);
        s.SerializeValue(ref Reward);
    }

    public bool Equals(MissionData o) =>
        Id == o.Id && Type == o.Type && House == o.House && Small == o.Small && Medium == o.Medium &&
        Large == o.Large && Distance == o.Distance && Difficulty == o.Difficulty && TimeLimit == o.TimeLimit && Reward == o.Reward;

    public override bool Equals(object obj) => obj is MissionData o && Equals(o);
    public override int GetHashCode() => Id;

    // ---- text helpers for the screen ----

    public string TypeName => Type == MissionType.Deliver ? "DELIVER" : "PICK UP RETURN";

    public string PackagesText
    {
        get
        {
            var parts = new System.Collections.Generic.List<string>();
            if (Large > 0) parts.Add(Large + " large");
            if (Medium > 0) parts.Add(Medium + " medium");
            if (Small > 0) parts.Add(Small + " small");
            return parts.Count == 0 ? "none" : string.Join(", ", parts);
        }
    }

    public string DistanceText => Distance >= 1000f ? (Distance / 1000f).ToString("0.0") + " km" : Mathf.RoundToInt(Distance) + " m";

    public string DifficultyText => Difficulty <= 1 ? "Easy" : Difficulty == 2 ? "Medium" : "Hard";

    public static string Clock(double seconds)
    {
        int s = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }
}

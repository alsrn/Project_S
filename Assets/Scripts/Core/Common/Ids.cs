using System;

namespace ProjectS.Core
{
    // 장부 안의 엔티티는 객체 참조가 아니라 ID 로 서로를 가리킨다 (설계서 2.2).
    // Value 0 은 "없음"이다. 발급은 장부(또는 ActionScheduler)의 카운터가 한다 — static 카운터를 쓰지 않는다.

    public readonly struct UnitId : IEquatable<UnitId>, IComparable<UnitId>
    {
        public readonly int Value;
        public UnitId(int value) { Value = value; }
        public static UnitId None => default;
        public bool IsValid => Value > 0;
        public bool Equals(UnitId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is UnitId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(UnitId other) => Value.CompareTo(other.Value);
        public static bool operator ==(UnitId a, UnitId b) => a.Value == b.Value;
        public static bool operator !=(UnitId a, UnitId b) => a.Value != b.Value;
        public override string ToString() => IsValid ? $"U{Value}" : "U-";
    }

    public readonly struct MapObjectId : IEquatable<MapObjectId>, IComparable<MapObjectId>
    {
        public readonly int Value;
        public MapObjectId(int value) { Value = value; }
        public static MapObjectId None => default;
        public bool IsValid => Value > 0;
        public bool Equals(MapObjectId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is MapObjectId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(MapObjectId other) => Value.CompareTo(other.Value);
        public static bool operator ==(MapObjectId a, MapObjectId b) => a.Value == b.Value;
        public static bool operator !=(MapObjectId a, MapObjectId b) => a.Value != b.Value;
        public override string ToString() => IsValid ? $"O{Value}" : "O-";
    }

    public readonly struct CardId : IEquatable<CardId>, IComparable<CardId>
    {
        public readonly int Value;
        public CardId(int value) { Value = value; }
        public static CardId None => default;
        public bool IsValid => Value > 0;
        public bool Equals(CardId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is CardId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(CardId other) => Value.CompareTo(other.Value);
        public static bool operator ==(CardId a, CardId b) => a.Value == b.Value;
        public static bool operator !=(CardId a, CardId b) => a.Value != b.Value;
        public override string ToString() => IsValid ? $"C{Value}" : "C-";
    }

    /// <summary>Queue 에 등록된 ActionInstance 의 ID. 장부 밖(ActionScheduler)에서 발급한다.</summary>
    public readonly struct ActionId : IEquatable<ActionId>, IComparable<ActionId>
    {
        public readonly int Value;
        public ActionId(int value) { Value = value; }
        public static ActionId None => default;
        public bool IsValid => Value > 0;
        public bool Equals(ActionId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is ActionId other && Equals(other);
        public override int GetHashCode() => Value;
        public int CompareTo(ActionId other) => Value.CompareTo(other.Value);
        public static bool operator ==(ActionId a, ActionId b) => a.Value == b.Value;
        public static bool operator !=(ActionId a, ActionId b) => a.Value != b.Value;
        public override string ToString() => IsValid ? $"A{Value}" : "A-";
    }
}

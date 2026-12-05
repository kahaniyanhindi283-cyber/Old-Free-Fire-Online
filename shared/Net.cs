using System.Numerics;
using System.Text;

namespace FFO.Shared;

public enum ClientOp : byte
{
    Hello = 1,
    Input = 2,
    Shoot = 3,
    Action = 4,
    Lobby = 5,
    Ping = 6,
    LeaveMatch = 7,
}

public enum ServerOp : byte
{
    Welcome = 100,
    Error = 101,
    Lobby = 102,
    MatchStart = 103,
    Snapshot = 104,
    Events = 105,
    Pong = 106,
    MatchEnd = 107,
    ServerInfo = 108,
}

public enum ActionKind : byte
{
    Reload = 0,
    SwitchWeapon = 1,
    Pickup = 2,
    DropWeapon = 3,
    UseMedkit = 4,
    UseArmor = 5,
    EnterVehicle = 6,
    ExitVehicle = 7,
    DeployChute = 8,
    Emote = 9,
    Revive = 10,
    JumpFromPlane = 11,
    EquipWeaponSkin = 12,
}

public enum GameEventKind : byte
{
    Shot = 0,
    Hit = 1,
    Kill = 2,
    Downed = 3,
    ZonePhase = 4,
    Pickup = 5,
    VehicleEnter = 6,
    VehicleExit = 7,
    VehicleDestroyed = 8,
    Emote = 9,
    PlayerLanded = 10,
    Revived = 11,
}

public sealed class ByteWriter
{
    private byte[] _buffer;
    private int _position;

    public ByteWriter(int capacity = 1500)
    {
        _buffer = new byte[capacity];
    }

    public int Length => _position;
    public byte[] Buffer => _buffer;

    private void Ensure(int extra)
    {
        if (_position + extra <= _buffer.Length) return;
        int size = _buffer.Length;
        while (size < _position + extra) size *= 2;
        Array.Resize(ref _buffer, size);
    }

    public void U8(byte v) { Ensure(1); _buffer[_position++] = v; }
    public void Bool(bool v) => U8(v ? (byte)1 : (byte)0);
    public void I8(sbyte v) => U8((byte)v);
    public void U16(ushort v) { Ensure(2); _buffer[_position++] = (byte)(v & 0xFF); _buffer[_position++] = (byte)(v >> 8); }
    public void I16(short v) => U16((ushort)v);
    public void U32(uint v) { Ensure(4); _buffer[_position++] = (byte)v; _buffer[_position++] = (byte)(v >> 8); _buffer[_position++] = (byte)(v >> 16); _buffer[_position++] = (byte)(v >> 24); }
    public void I32(int v) => U32((uint)v);
    public void F32(float v) => I32(BitConverter.SingleToInt32Bits(v));

    public void Pos(Vector3 p)
    {
        I16(Q.Pos(p.X));
        I16(Q.Pos(p.Y));
        I16(Q.Pos(p.Z));
    }

    public void String(string s, int max = 200)
    {
        if (s == null) s = string.Empty;
        if (s.Length > max) s = s[..max];
        var bytes = Encoding.UTF8.GetBytes(s);
        U16((ushort)bytes.Length);
        Ensure(bytes.Length);
        Array.Copy(bytes, 0, _buffer, _position, bytes.Length);
        _position += bytes.Length;
    }

    public byte[] ToArray()
    {
        var outBytes = new byte[_position];
        Array.Copy(_buffer, outBytes, _position);
        return outBytes;
    }
}

public sealed class ByteReader
{
    private readonly byte[] _buffer;
    private int _position;

    public ByteReader(byte[] buffer, int offset = 0)
    {
        _buffer = buffer;
        _position = offset;
    }

    public int Position => _position;
    public int Remaining => _buffer.Length - _position;
    public bool End => _position >= _buffer.Length;

    public byte U8()
    {
        if (_position >= _buffer.Length) return 0;
        return _buffer[_position++];
    }

    public bool Bool() => U8() != 0;

    public sbyte I8() => (sbyte)U8();

    public ushort U16()
    {
        if (_position + 2 > _buffer.Length) { _position = _buffer.Length; return 0; }
        ushort v = (ushort)(_buffer[_position] | (_buffer[_position + 1] << 8));
        _position += 2;
        return v;
    }

    public short I16() => (short)U16();

    public uint U32()
    {
        if (_position + 4 > _buffer.Length) { _position = _buffer.Length; return 0; }
        uint v = (uint)(_buffer[_position] | (_buffer[_position + 1] << 8) |
                        (_buffer[_position + 2] << 16) | (_buffer[_position + 3] << 24));
        _position += 4;
        return v;
    }

    public int I32() => (int)U32();

    public float F32() => BitConverter.Int32BitsToSingle(I32());

    public Vector3 Pos() => new(Q.UnPos(I16()), Q.UnPos(I16()), Q.UnPos(I16()));

    public string String()
    {
        int len = U16();
        if (len <= 0 || _position + len > _buffer.Length) return string.Empty;
        var s = Encoding.UTF8.GetString(_buffer, _position, len);
        _position += len;
        return s;
    }
}

/// <summary>One tick of player input, produced by the client and applied by the server.</summary>
public struct NetInput
{
    public uint Seq;
    public ushort DtMs;
    public sbyte MoveX;
    public sbyte MoveZ;
    public sbyte Yaw;
    public sbyte Pitch;
    public ushort Buttons;

    public float MoveXF => Math.Clamp(MoveX / 127f, -1f, 1f);
    public float MoveZF => Math.Clamp(MoveZ / 127f, -1f, 1f);
    public float YawDeg => Q.UnAngle8(Yaw);
    public float PitchDeg => Q.UnPitch8(Pitch);
    public InputButtons Flags => (InputButtons)Buttons;
    public float Dt => Math.Clamp(DtMs / 1000f, 0.005f, 0.2f);

    public static NetInput From(ByteReader r) => new()
    {
        Seq = r.U32(),
        DtMs = r.U16(),
        MoveX = r.I8(),
        MoveZ = r.I8(),
        Yaw = r.I8(),
        Pitch = r.I8(),
        Buttons = r.U16(),
    };

    public void Write(ByteWriter w)
    {
        w.U32(Seq);
        w.U16(DtMs);
        w.I8(MoveX);
        w.I8(MoveZ);
        w.I8(Yaw);
        w.I8(Pitch);
        w.U16(Buttons);
    }

    public static NetInput Encode(uint seq, float dt, float moveX, float moveZ, float yaw, float pitch, InputButtons buttons)
    {
        return new NetInput
        {
            Seq = seq,
            DtMs = (ushort)Math.Clamp((int)MathF.Round(dt * 1000f), 5, 200),
            MoveX = (sbyte)Math.Clamp((int)MathF.Round(Math.Clamp(moveX, -1f, 1f) * 127f), -127, 127),
            MoveZ = (sbyte)Math.Clamp((int)MathF.Round(Math.Clamp(moveZ, -1f, 1f) * 127f), -127, 127),
            Yaw = Q.Angle8(yaw),
            Pitch = Q.Pitch8(pitch),
            Buttons = (ushort)buttons,
        };
    }
}

public sealed class PlayerSnapshot
{
    public int Id;
    public byte Team;
    public Vector3 Position;
    public float Yaw;
    public float Pitch;
    public byte Health;
    public byte Armor;
    public byte State;
    public byte Flags;
    public byte WeaponId;
    public byte Kills;

    public bool Alive => (Flags & PlayerFlags.Alive) != 0;

    public void Write(ByteWriter w, bool includeHealth)
    {
        w.I32(Id);
        w.Pos(Position);
        w.I8(Q.Angle8(Yaw));
        w.I8(Q.Pitch8(Pitch));
        w.U8(includeHealth ? Health : (byte)0);
        w.U8(includeHealth ? Armor : (byte)0);
        w.U8(State);
        w.U8(Flags);
        w.U8(WeaponId);
        w.U8(Team);
    }

    public static PlayerSnapshot Read(ByteReader r, bool includeHealth)
    {
        var p = new PlayerSnapshot
        {
            Id = r.I32(),
            Position = r.Pos(),
            Yaw = Q.UnAngle8(r.I8()),
            Pitch = Q.UnPitch8(r.I8()),
        };
        p.Health = r.U8();
        p.Armor = r.U8();
        p.State = r.U8();
        p.Flags = r.U8();
        p.WeaponId = r.U8();
        p.Team = r.U8();
        return p;
    }
}

public sealed class VehicleSnapshot
{
    public ushort Id;
    public byte Kind;
    public Vector3 Position;
    public float Yaw;
    public byte Health;
    public int DriverId;   // 0 = empty
    public byte Seats;

    public void Write(ByteWriter w)
    {
        w.U16(Id);
        w.U8(Kind);
        w.Pos(Position);
        w.I8(Q.Angle8(Yaw));
        w.U8(Health);
        w.I32(DriverId);
        w.U8(Seats);
    }

    public static VehicleSnapshot Read(ByteReader r) => new()
    {
        Id = r.U16(),
        Kind = r.U8(),
        Position = r.Pos(),
        Yaw = Q.UnAngle8(r.I8()),
        Health = r.U8(),
        DriverId = r.I32(),
        Seats = r.U8(),
    };
}

public sealed class ZoneSnapshot
{
    public Vector3 Center;
    public float Radius;
    public Vector3 NextCenter;
    public float NextRadius;
    public byte Phase;
    public bool Shrinking;
    public float SecondsLeft;

    public void Write(ByteWriter w)
    {
        w.U16(Q.Zone(Center.X + GameConstants.MapHalfSize));
        w.U16(Q.Zone(Center.Z + GameConstants.MapHalfSize));
        w.U16(Q.Zone(Radius));
        w.U16(Q.Zone(NextCenter.X + GameConstants.MapHalfSize));
        w.U16(Q.Zone(NextCenter.Z + GameConstants.MapHalfSize));
        w.U16(Q.Zone(NextRadius));
        w.U8(Phase);
        w.Bool(Shrinking);
        w.U16((ushort)Math.Clamp((int)(SecondsLeft * 10f), 0, 65535));
    }

    public static ZoneSnapshot Read(ByteReader r)
    {
        float ox = Q.UnZone(r.U16()) - GameConstants.MapHalfSize;
        float oz = Q.UnZone(r.U16()) - GameConstants.MapHalfSize;
        float radius = Q.UnZone(r.U16());
        float nx = Q.UnZone(r.U16()) - GameConstants.MapHalfSize;
        float nz = Q.UnZone(r.U16()) - GameConstants.MapHalfSize;
        float nr = Q.UnZone(r.U16());
        return new ZoneSnapshot
        {
            Center = new Vector3(ox, 0f, oz),
            Radius = radius,
            NextCenter = new Vector3(nx, 0f, nz),
            NextRadius = nr,
            Phase = r.U8(),
            Shrinking = r.Bool(),
            SecondsLeft = r.U16() / 10f,
        };
    }
}

public sealed class PlaneSnapshot
{
    public Vector3 Position;
    public float Yaw;
    public bool Active;
    public bool CanJump;

    public void Write(ByteWriter w)
    {
        w.Pos(Position);
        w.I8(Q.Angle8(Yaw));
        w.Bool(Active);
        w.Bool(CanJump);
    }

    public static PlaneSnapshot Read(ByteReader r) => new()
    {
        Position = r.Pos(),
        Yaw = Q.UnAngle8(r.I8()),
        Active = r.Bool(),
        CanJump = r.Bool(),
    };
}

public sealed class GroundItemNet
{
    public int Id;
    public byte Kind;
    public byte ItemId;
    public byte Quantity;
    public Vector3 Position;

    public void Write(ByteWriter w)
    {
        w.I32(Id);
        w.U8(Kind);
        w.U8(ItemId);
        w.U8(Quantity);
        w.Pos(Position);
    }

    public static GroundItemNet Read(ByteReader r) => new()
    {
        Id = r.I32(),
        Kind = r.U8(),
        ItemId = r.U8(),
        Quantity = r.U8(),
        Position = r.Pos(),
    };
}

public sealed class Snapshot
{
    public uint Tick;
    public uint ServerTimeMs;
    public ZoneSnapshot Zone = new();
    public PlaneSnapshot Plane = new();
    public PlayerSnapshot Self;
    public readonly List<PlayerSnapshot> Others = new();
    public readonly List<VehicleSnapshot> Vehicles = new();
    public readonly List<GroundItemNet> NewItems = new();
    public readonly List<int> RemovedItems = new();
    public byte AlivePlayers;
    public byte TeamAlive;
    public ushort AmmoReserve;
    public byte Medkits;
    public byte ArmorKits;

    public byte[] Encode()
    {
        var w = new ByteWriter(1500);
        w.U8((byte)ServerOp.Snapshot);
        w.U32(Tick);
        w.U32(ServerTimeMs);
        Zone.Write(w);
        Plane.Write(w);
        Self.Write(w, true);
        w.U8(AlivePlayers);
        w.U8(TeamAlive);
        w.U16(AmmoReserve);
        w.U8(Medkits);
        w.U8(ArmorKits);

        w.U8((byte)Math.Min(Others.Count, 63));
        for (int i = 0; i < Others.Count && i < 63; i++) Others[i].Write(w, true);

        w.U8((byte)Math.Min(Vehicles.Count, 31));
        for (int i = 0; i < Vehicles.Count && i < 31; i++) Vehicles[i].Write(w);

        w.U8((byte)Math.Min(NewItems.Count, 15));
        for (int i = 0; i < NewItems.Count && i < 15; i++) NewItems[i].Write(w);

        w.U8((byte)Math.Min(RemovedItems.Count, 20));
        for (int i = 0; i < RemovedItems.Count && i < 20; i++) w.I32(RemovedItems[i]);

        return w.ToArray();
    }

    public static Snapshot Decode(byte[] data)
    {
        var r = new ByteReader(data, 1);
        var s = new Snapshot
        {
            Tick = r.U32(),
            ServerTimeMs = r.U32(),
            Zone = ZoneSnapshot.Read(r),
            Plane = PlaneSnapshot.Read(r),
            Self = PlayerSnapshot.Read(r, true),
        };
        s.AlivePlayers = r.U8();
        s.TeamAlive = r.U8();
        s.AmmoReserve = r.U16();
        s.Medkits = r.U8();
        s.ArmorKits = r.U8();

        int otherCount = r.U8();
        for (int i = 0; i < otherCount && !r.End; i++) s.Others.Add(PlayerSnapshot.Read(r, true));

        int vehCount = r.U8();
        for (int i = 0; i < vehCount && !r.End; i++) s.Vehicles.Add(VehicleSnapshot.Read(r));

        int itemCount = r.U8();
        for (int i = 0; i < itemCount && !r.End; i++) s.NewItems.Add(GroundItemNet.Read(r));

        int removed = r.U8();
        for (int i = 0; i < removed && !r.End; i++) s.RemovedItems.Add(r.I32());

        return s;
    }
}

public sealed class GameEvent
{
    public GameEventKind Kind;
    public int ActorId;
    public int TargetId;
    public Vector3 Position;
    public Vector3 Direction;
    public byte WeaponId;
    public byte Amount;
    public string Text;

    public void Write(ByteWriter w)
    {
        w.U8((byte)Kind);
        w.I32(ActorId);
        w.I32(TargetId);
        w.Pos(Position);
        w.I8(Q.Angle8(Direction.X * 90f));
        w.I8(Q.Angle8(Direction.Z * 90f));
        w.I8(Q.Pitch8(-Direction.Y * 90f));
        w.U8(WeaponId);
        w.U8(Amount);
        w.String(Text ?? string.Empty, 48);
    }

    public static GameEvent Read(ByteReader r)
    {
        var e = new GameEvent
        {
            Kind = (GameEventKind)r.U8(),
            ActorId = r.I32(),
            TargetId = r.I32(),
            Position = r.Pos(),
        };
        float dx = Q.UnAngle8(r.I8()) / 90f;
        float dz = Q.UnAngle8(r.I8()) / 90f;
        float dy = -Q.UnPitch8(r.I8()) / 90f;
        e.Direction = new Vector3(dx, dy, dz);
        e.WeaponId = r.U8();
        e.Amount = r.U8();
        e.Text = r.String();
        return e;
    }
}

public static class EventCodec
{
    public static byte[] Encode(uint tick, List<GameEvent> events)
    {
        var w = new ByteWriter(900);
        w.U8((byte)ServerOp.Events);
        w.U32(tick);
        w.U8((byte)Math.Min(events.Count, 40));
        for (int i = 0; i < events.Count && i < 40; i++) events[i].Write(w);
        return w.ToArray();
    }

    public static (uint Tick, List<GameEvent> Events) Decode(byte[] data)
    {
        var r = new ByteReader(data, 1);
        uint tick = r.U32();
        int count = r.U8();
        var list = new List<GameEvent>(count);
        for (int i = 0; i < count && !r.End; i++) list.Add(GameEvent.Read(r));
        return (tick, list);
    }
}

/// <summary>
/// Encodes the match-start roster as a compact binary packet that is split into
/// several datagrams. A 50-player roster (ids, names, cosmetics, rank) is far too
/// large for one safe UDP datagram, so the roster travels as numbered chunks and
/// the client reassembles them with <see cref="MatchStartAssembler"/>.
/// </summary>
public static class MatchStartCodec
{
    public const int MaxChunkBytes = 1000;

    private static void WritePlayer(ByteWriter w, MatchPlayerDto p)
    {
        w.I32(p.Id);
        w.U8(p.Team);
        w.String(p.Name, 16);
        w.String(p.Character, 16);
        w.String(p.Bundle, 20);
        w.String(p.Pet, 16);
        w.String(p.WeaponSkin, 20);
        w.String(p.Parachute, 20);
        w.String(p.Backpack, 20);
        w.String(p.Emote, 16);
        w.I32(p.RankPoints);
        w.Bool(p.Self);
    }

    private static MatchPlayerDto ReadPlayer(ByteReader r) => new()
    {
        Id = r.I32(),
        Team = r.U8(),
        Name = r.String(),
        Character = r.String(),
        Bundle = r.String(),
        Pet = r.String(),
        WeaponSkin = r.String(),
        Parachute = r.String(),
        Backpack = r.String(),
        Emote = r.String(),
        RankPoints = r.I32(),
        Self = r.Bool(),
    };

    /// <summary>
    /// Splits the roster into datagrams, marking the entry that belongs to <paramref name="selfPlayerId"/>.
    /// </summary>
    public static List<byte[]> Encode(MatchStartDto dto, int selfPlayerId)
    {
        var packets = new List<byte[]>();
        var players = dto.Players ?? new List<MatchPlayerDto>();
        int index = 0;
        int chunkIndex = 0;

        // Pre-compute chunk count so every packet can carry it.
        var chunks = new List<List<MatchPlayerDto>>();
        var probe = new ByteWriter(MaxChunkBytes * 2);
        var current = new List<MatchPlayerDto>();
        int headerBudget = chunkIndex == 0 ? 0 : 0;
        _ = headerBudget;

        while (index < players.Count || chunks.Count == 0)
        {
            var batch = new List<MatchPlayerDto>();
            probe = new ByteWriter(MaxChunkBytes * 2);
            for (; index < players.Count; index++)
            {
                var before = probe.Length;
                WritePlayer(probe, players[index]);
                if (probe.Length > MaxChunkBytes && batch.Count > 0)
                {
                    // Roll back this player; it belongs to the next chunk.
                    probe = new ByteWriter(MaxChunkBytes * 2);
                    foreach (var kept in batch) WritePlayer(probe, kept);
                    break;
                }
                _ = before;
                batch.Add(players[index]);
            }
            chunks.Add(batch);
            if (players.Count == 0) break;
        }

        current = null;
        _ = current;

        for (int c = 0; c < chunks.Count; c++)
        {
            var w = new ByteWriter(MaxChunkBytes * 2);
            w.U8((byte)ServerOp.MatchStart);
            w.U8((byte)c);
            w.U8((byte)chunks.Count);
            bool hasHeader = c == 0;
            w.Bool(hasHeader);
            if (hasHeader)
            {
                w.String(dto.MatchId, 24);
                w.String(dto.Mode, 16);
                w.I32(dto.Seed);
                w.F32(dto.Countdown);
                w.F32(dto.PlaneStartX);
                w.F32(dto.PlaneStartZ);
                w.F32(dto.PlaneEndX);
                w.F32(dto.PlaneEndZ);
                w.U8((byte)Math.Clamp(dto.TeamSize, 0, 255));
                w.U8((byte)Math.Min(players.Count, 255));
            }
            w.U8((byte)chunks[c].Count);
            foreach (var p in chunks[c])
            {
                p.Self = p.Id == selfPlayerId;
                WritePlayer(w, p);
            }
            packets.Add(w.ToArray());
        }
        return packets;
    }
}

/// <summary>Reassembles the chunked match-start roster sent by <see cref="MatchStartCodec"/>.</summary>
public sealed class MatchStartAssembler
{
    private MatchStartDto _dto;
    private List<MatchPlayerDto> _players;
    private bool[] _received;
    private int _chunkCount = -1;

    public bool Complete => _chunkCount > 0 && _received != null && Array.TrueForAll(_received, r => r);

    /// <summary>Feeds one datagram; returns the roster once every chunk has arrived.</summary>
    public MatchStartDto Add(byte[] data)
    {
        var r = new ByteReader(data, 1);
        int chunkIndex = r.U8();
        int chunkCount = r.U8();
        bool hasHeader = r.Bool();

        if (chunkCount <= 0 || chunkIndex >= chunkCount) return null;
        if (_chunkCount != chunkCount)
        {
            _chunkCount = chunkCount;
            _received = new bool[chunkCount];
            _players = new List<MatchPlayerDto>();
            _dto = null;
        }
        if (_received[chunkIndex]) return Complete ? _dto : null;

        if (hasHeader)
        {
            _dto = new MatchStartDto
            {
                MatchId = r.String(),
                Mode = r.String(),
                Seed = r.I32(),
                Countdown = r.F32(),
                PlaneStartX = r.F32(),
                PlaneStartZ = r.F32(),
                PlaneEndX = r.F32(),
                PlaneEndZ = r.F32(),
                TeamSize = r.U8(),
            };
            r.U8(); // total player count, informational
        }

        int count = r.U8();
        for (int i = 0; i < count && !r.End; i++)
        {
            // Header arrives on chunk 0, which is not necessarily first over the wire.
            if (_dto == null)
            {
                _dto = new MatchStartDto();
            }
            var p = new MatchPlayerDto
            {
                Id = r.I32(),
                Team = r.U8(),
                Name = r.String(),
                Character = r.String(),
                Bundle = r.String(),
                Pet = r.String(),
                WeaponSkin = r.String(),
                Parachute = r.String(),
                Backpack = r.String(),
                Emote = r.String(),
                RankPoints = r.I32(),
                Self = r.Bool(),
            };
            _players.Add(p);
        }

        _received[chunkIndex] = true;
        if (!Complete) return null;

        _dto.Players = _players.OrderBy(p => p.Id).ToList();
        return _dto;
    }
}

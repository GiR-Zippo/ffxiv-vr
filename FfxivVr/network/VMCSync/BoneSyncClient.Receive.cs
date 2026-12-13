using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Threading;

namespace FfxivVR;

public unsafe partial class BoneSyncClient
{
    private sealed class RemoteFrame
    {
        public ulong ClientId;
        public Vector3 WorldPos;
        public double ReceivedAt;
        public string[] Names = Array.Empty<string>();
        public readonly Dictionary<string, (Quaternion Rot, Vector3 Pos)> Bones = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly ConcurrentDictionary<ulong, RemoteFrame> remoteFrames = new();
    private double lastPrune;
    private static readonly Dictionary<nint, string[]> boneNames = new();

    private static string[] GetBoneNames(hkaSkeleton* hk)
    {
        if (boneNames.TryGetValue((nint)hk, out var n) && n.Length == hk->Bones.Length) return n;
        n = new string[hk->Bones.Length];
        for (var i = 0; i < n.Length; i++) n[i] = hk->Bones[i].Name.String ?? "";
        return boneNames[(nint)hk] = n;
    }

    private static bool ReadExact(NetworkStream s, byte[] buffer, int count)
    {
        var total = 0;
        while (total < count)
        {
            var read = s.Read(buffer, total, count - total);
            if (read <= 0)
            {
                return false;
            }
            total += read;
        }
        return true;
    }

    private static bool Valid(Quaternion q, Vector3 p)
    {
        return float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W)
            && float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)
            && p.LengthSquared() < 2500f;
    }

    private static Quaternion UnpackQuat(uint v)
    {
        Span<float> a = stackalloc float[4];
        var big = (int)(v & 3);
        var k = 0;
        var sum = 0f;
        for (var i = 0; i < 4; i++)
        {
            if (i == big) continue;
            var q10 = (v >> (2 + 10 * k++)) & 1023;
            a[i] = ((q10 / 1023f) * 2f - 1f) / 1.41421356f;
            sum += a[i] * a[i];
        }
        a[big] = MathF.Sqrt(MathF.Max(0f, 1f - sum));
        return new Quaternion(a[0], a[1], a[2], a[3]);
    }

    private void ReceiveLoop(CancellationToken token)
    {
        var lenBuf = new byte[4];
        while (!token.IsCancellationRequested && running)
        {
            var s = stream;
            if (s == null)
            {
                Thread.Sleep(50);
                continue;
            }
            try
            {
                if (!ReadExact(s, lenBuf, 4))
                {
                    throw new IOException("Stream closed");
                }
                var len = (int)BinaryPrimitives.ReadUInt32LittleEndian(lenBuf);
                if (len <= 0 || len > 1_048_576)
                {
                    throw new InvalidDataException($"Invalid frame length {len}");
                }
                var data = new byte[len];
                if (!ReadExact(s, data, len))
                {
                    throw new IOException("Incomplete frame");
                }
                if (Cfg.BoneSyncReceive)
                {
                    ParsePacket(data);
                }
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested || !running)
                {
                    break;
                }
                Log.Error($"Bone sync receive interrupted: {ex.Message}");
                Disconnect();
                Thread.Sleep(250);
            }
        }
    }

    private void ParsePacket(ReadOnlySpan<byte> data)
    {
        if (data.Length < BoneWire.HeaderSize)
        {
            return;
        }
        if (BinaryPrimitives.ReadUInt32LittleEndian(data[0..4]) != BoneWire.Magic
            || BinaryPrimitives.ReadUInt16LittleEndian(data[4..6]) != BoneWire.Version)
        {
            return;
        }
        var clientId = BinaryPrimitives.ReadUInt64LittleEndian(data[8..16]);
        var type = (BoneWire.PacketType)BinaryPrimitives.ReadUInt32LittleEndian(data[24..28]);
        var payloadLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[28..32]);
        var payload = data.Slice(BoneWire.HeaderSize, Math.Max(0, Math.Min(data.Length - BoneWire.HeaderSize, payloadLength)));
        if (payload.Length < 14)
        {
            return;
        }

        var worldPos = new Vector3(
            BinaryPrimitives.ReadSingleLittleEndian(payload[0..4]),
            BinaryPrimitives.ReadSingleLittleEndian(payload[4..8]),
            BinaryPrimitives.ReadSingleLittleEndian(payload[8..12]));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(payload[12..14]);

        if (type == BoneWire.PacketType.FinalBonesDelta)
        {
            ParseDelta(clientId, worldPos, count, payload);
            return;
        }
        if (type != BoneWire.PacketType.FinalBones)
        {
            return;
        }

        var frame = new RemoteFrame { ClientId = clientId, WorldPos = worldPos, ReceivedAt = Now() };
        var names = new List<string>(count);
        var pos = 14;
        for (var i = 0; i < count; i++)
        {
            if (pos + 1 > payload.Length)
            {
                break;
            }
            int nameLen = payload[pos++];
            if (pos + nameLen + 28 > payload.Length)
            {
                break;
            }
            var name = Encoding.UTF8.GetString(payload.Slice(pos, nameLen));
            names.Add(name);
            pos += nameLen;
            var rot = new Quaternion(
                BinaryPrimitives.ReadSingleLittleEndian(payload[pos..]),
                BinaryPrimitives.ReadSingleLittleEndian(payload[(pos + 4)..]),
                BinaryPrimitives.ReadSingleLittleEndian(payload[(pos + 8)..]),
                BinaryPrimitives.ReadSingleLittleEndian(payload[(pos + 12)..]));
            pos += 16;
            var p = new Vector3(
                BinaryPrimitives.ReadSingleLittleEndian(payload[pos..]),
                BinaryPrimitives.ReadSingleLittleEndian(payload[(pos + 4)..]),
                BinaryPrimitives.ReadSingleLittleEndian(payload[(pos + 8)..]));
            pos += 12;
            if (!Valid(rot, p))
            {
                continue;
            }
            frame.Bones[name] = (Quaternion.Normalize(rot), p);
        }
        frame.Names = names.ToArray();
        remoteFrames[clientId] = frame;
    }

    private void ParseDelta(ulong clientId, Vector3 worldPos, int count, ReadOnlySpan<byte> payload)
    {
        if (!remoteFrames.TryGetValue(clientId, out var old) || old.Names.Length == 0)
        {
            return;
        }
        var frame = new RemoteFrame { ClientId = clientId, Names = old.Names, WorldPos = worldPos, ReceivedAt = Now() };
        foreach (var kv in old.Bones)
        {
            frame.Bones[kv.Key] = kv.Value;
        }
        var o = 14;
        for (var i = 0; i < count; i++)
        {
            if (o + 6 > payload.Length)
            {
                break;
            }
            var raw = BinaryPrimitives.ReadUInt16LittleEndian(payload[o..]);
            o += 2;
            var rot = UnpackQuat(BinaryPrimitives.ReadUInt32LittleEndian(payload[o..]));
            o += 4;
            var idx = raw & 0x7FFF;
            if (idx >= frame.Names.Length)
            {
                break;
            }
            var name = frame.Names[idx];
            var p = frame.Bones.TryGetValue(name, out var cur) ? cur.Pos : default;
            if ((raw & 0x8000) != 0)
            {
                if (o + 6 > payload.Length)
                {
                    break;
                }
                p = new Vector3(
                    (float)BinaryPrimitives.ReadHalfLittleEndian(payload[o..]),
                    (float)BinaryPrimitives.ReadHalfLittleEndian(payload[(o + 2)..]),
                    (float)BinaryPrimitives.ReadHalfLittleEndian(payload[(o + 4)..]));
                o += 6;
            }
            if (!Valid(rot, p))
            {
                continue;
            }
            frame.Bones[name] = (Quaternion.Normalize(rot), p);
        }
        remoteFrames[clientId] = frame;
    }

    public void ApplyRemote()
    {
        if (!Cfg.BoneSyncEnabled || !Cfg.BoneSyncReceive || remoteFrames.IsEmpty)
        {
            return;
        }
        var local = AppFactory.ObjectTable.LocalPlayer;
        if (local == null)
        {
            return;
        }
        var now = Now();
        if (now - lastPrune > 1.0)
        {
            lastPrune = now;
            foreach (var kv in remoteFrames)
            {
                if (now - kv.Value.ReceivedAt > 5.0)
                {
                    remoteFrames.TryRemove(kv.Key, out _);
                }
            }
        }

        var maxSq = Cfg.BoneSyncMaxDistance * Cfg.BoneSyncMaxDistance;
        var blend = Math.Clamp(Cfg.BoneSyncBlend, 0f, 1f);
        if (blend <= 0.001f)
        {
            return;
        }
        foreach (var obj in AppFactory.ObjectTable)
        {
            if (obj.EntityId == local.EntityId || obj.ObjectKind != Dalamud.Game.ClientState.Objects.Enums.ObjectKind.Pc)
            {
                continue;
            }
            var chara = (Character*)obj.Address;
            if (chara == null)
            {
                continue;
            }
            var draw = (CharacterBase*)chara->GameObject.DrawObject;
            if (draw == null || draw->Skeleton == null)
            {
                continue;
            }
            if (!remoteFrames.TryGetValue(chara->ContentId, out var frame))
            {
                continue;
            }
            if (now - frame.ReceivedAt > 2.0 || frame.Bones.Count == 0)
            {
                continue;
            }
            if (Vector3.DistanceSquared(frame.WorldPos, obj.Position) > maxSq)
            {
                continue;
            }
            ApplyFrame(draw->Skeleton, frame, blend);
        }
    }

    private static void ApplyFrame(Skeleton* skel, RemoteFrame frame, float blend)
    {
        for (var p = 0; p < skel->PartialSkeletonCount; p++)
        {
            var pose = skel->PartialSkeletons[p].GetHavokPose(0);
            if (pose == null || pose->Skeleton == null)
            {
                continue;
            }
            var hk = pose->Skeleton;
            var names = GetBoneNames(hk);
            var count = Math.Min(hk->Bones.Length, pose->ModelPose.Length);
            for (var b = 0; b < count; b++)
            {
                var name = names[b];
                if (string.IsNullOrEmpty(name) || !frame.Bones.TryGetValue(name, out var sample))
                {
                    continue;
                }
                var tr = pose->AccessBoneModelSpace(b, hkaPose.PropagateOrNot.DontPropagate);
                var rot = sample.Rot;
                if (blend < 0.999f)
                {
                    var cur = Quaternion.Normalize(new Quaternion(tr->Rotation.X, tr->Rotation.Y, tr->Rotation.Z, tr->Rotation.W));
                    rot = Quaternion.Normalize(Quaternion.Slerp(cur, sample.Rot, blend));
                    tr->Translation.X += (sample.Pos.X - tr->Translation.X) * blend;
                    tr->Translation.Y += (sample.Pos.Y - tr->Translation.Y) * blend;
                    tr->Translation.Z += (sample.Pos.Z - tr->Translation.Z) * blend;
                }
                else
                {
                    tr->Translation.X = sample.Pos.X;
                    tr->Translation.Y = sample.Pos.Y;
                    tr->Translation.Z = sample.Pos.Z;
                }
                tr->Rotation.X = rot.X;
                tr->Rotation.Y = rot.Y;
                tr->Rotation.Z = rot.Z;
                tr->Rotation.W = rot.W;
            }
        }
    }
}
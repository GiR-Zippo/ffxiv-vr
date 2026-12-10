using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FfxivVR;

internal static class BoneWire
{
    public const uint Magic = 0x58495642;
    public const ushort Version = 1;
    public const int HeaderSize = 32;
    public const ushort HasWorldPos = 1;

    public enum PacketType : uint { FinalBones = 1, Heartbeat = 2, FinalBonesDelta = 3 }

    public static byte[] Frame(ulong clientId, uint map, uint world, PacketType type, ReadOnlySpan<byte> payload)
    {
        var total = HeaderSize + payload.Length;
        var packet = new byte[4 + total];
        var s = packet.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s[0..4], (uint)total);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..8], Magic);
        BinaryPrimitives.WriteUInt16LittleEndian(s[8..10], Version);
        BinaryPrimitives.WriteUInt16LittleEndian(s[10..12], HasWorldPos);
        BinaryPrimitives.WriteUInt64LittleEndian(s[12..20], clientId);
        BinaryPrimitives.WriteUInt32LittleEndian(s[20..24], map);
        BinaryPrimitives.WriteUInt32LittleEndian(s[24..28], world);
        BinaryPrimitives.WriteUInt32LittleEndian(s[28..32], (uint)type);
        BinaryPrimitives.WriteUInt32LittleEndian(s[32..36], (uint)payload.Length);
        payload.CopyTo(s[36..]);
        return packet;
    }

    public static uint PackQuat(Quaternion q)
    {
        Span<float> a = stackalloc float[4] { q.X, q.Y, q.Z, q.W };
        var big = 0;
        for (var i = 1; i < 4; i++) if (MathF.Abs(a[i]) > MathF.Abs(a[big])) big = i;
        var sign = a[big] < 0 ? -1f : 1f;
        var v = (uint)big;
        var k = 0;
        for (var i = 0; i < 4; i++)
        {
            if (i == big) continue;
            var c = Math.Clamp(a[i] * sign * 1.41421356f, -1f, 1f);
            v |= (uint)MathF.Round((c * 0.5f + 0.5f) * 1023f) << (2 + 10 * k++);
        }
        return v;
    }
}

public unsafe partial class BoneSyncClient(Configuration configuration, GameState gameState, Logger logger) : IDisposable
{
    private Configuration Cfg => configuration;
    private Logger Log => logger;

    private sealed record Presence(ulong ContentId, uint MapId, uint World, Vector3 Pos);
    private readonly record struct Sample(string Name, Quaternion Rot, Vector3 Pos);

    private const double KeyInterval = 5.0;

    private readonly BlockingCollection<byte[]> sendQueue = new(32);
    private readonly Dictionary<string, (Quaternion Rot, Vector3 Pos)> lastSent = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Sample> samples = new(256);
    private readonly HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly object connLock = new();

    private TcpClient? tcp;
    private NetworkStream? stream;
    private CancellationTokenSource? cts;
    private Thread? sendThread;
    private Thread? recvThread;
    private string host = "";
    private int port;
    private volatile bool running;
    private volatile bool forceKey = true;
    private int reconnectDelayMs = 500;
    private Presence? presence;
    private double lastCapture;
    private double lastKey = -999;
    private double lastDelta;
    private double lastHeartbeat;
    private double pendingSince;
    private int keyCount;

    private static double Now() => Environment.TickCount64 / 1000.0;

    public void Capture()
    {
        UpdateConnection();
        if (!running)
        {
            return;
        }
        var chara = gameState.getCharacterOrGpose();
        if (chara == null)
        {
            return;
        }
        var draw = (CharacterBase*)chara->GameObject.DrawObject;
        if (draw == null || draw->Skeleton == null)
        {
            return;
        }
        var skel = draw->Skeleton;

        var now = Now();
        var wp = chara->Position;
        var worldPos = new Vector3(wp.X, wp.Y, wp.Z);
        var contentId = chara->ContentId;
        var mapId = AppFactory.ClientState.MapId;
        var world = (uint)chara->CurrentWorld;
        Volatile.Write(ref presence, new Presence(contentId, mapId, world, worldPos));

        if (now - lastCapture < 1.0 / Math.Clamp(configuration.BoneSyncRate, 1f, 60f))
        {
            return;
        }
        lastCapture = now;

        samples.Clear();
        seen.Clear();
        for (var p = 0; p < skel->PartialSkeletonCount; p++)
        {
            var pose = skel->PartialSkeletons[p].GetHavokPose(0);
            if (pose == null || pose->Skeleton == null)
            {
                continue;
            }
            var hk = pose->Skeleton;
            var count = Math.Min(hk->Bones.Length, pose->ModelPose.Length);
            for (var b = 0; b < count; b++)
            {
                var name = hk->Bones[b].Name.String;
                if (string.IsNullOrEmpty(name) || !seen.Add(name))
                {
                    continue;
                }
                var tr = pose->AccessBoneModelSpace(b, hkaPose.PropagateOrNot.DontPropagate);
                if (tr->Scale.X < 0.01f)
                {
                    continue;
                }
                var q = Quaternion.Normalize(new Quaternion(tr->Rotation.X, tr->Rotation.Y, tr->Rotation.Z, tr->Rotation.W));
                samples.Add(new Sample(name, q, new Vector3(tr->Translation.X, tr->Translation.Y, tr->Translation.Z)));
            }
        }
        if (samples.Count == 0)
        {
            return;
        }

        var isKey = forceKey || now - lastKey > KeyInterval || samples.Count != keyCount;
        if (!isKey)
        {
            SendDelta(now, worldPos, contentId, mapId, world);
        }
        else
        {
            SendKey(now, worldPos, contentId, mapId, world);
        }
    }

    private void SendDelta(double now, Vector3 worldPos, ulong contentId, uint mapId, uint world)
    {
        var entries = new List<(ushort Idx, uint Rot, Vector3? Pos)>(samples.Count);
        for (var i = 0; i < samples.Count; i++)
        {
            var s = samples[i];
            if (!lastSent.TryGetValue(s.Name, out var last))
            {
                continue;
            }
            var rotChanged = MathF.Abs(Quaternion.Dot(s.Rot, last.Rot)) < 0.99999f;
            var posChanged = Vector3.DistanceSquared(s.Pos, last.Pos) > 1e-6f;
            if (!rotChanged && !posChanged)
            {
                continue;
            }
            entries.Add(((ushort)i, BoneWire.PackQuat(s.Rot), posChanged ? s.Pos : null));
            lastSent[s.Name] = (s.Rot, posChanged ? s.Pos : last.Pos);
        }
        if (entries.Count == 0 && now - lastDelta < 0.5)
        {
            return;
        }
        lastDelta = now;

        var buf = new byte[14 + entries.Count * 12];
        var sp = buf.AsSpan();
        BinaryPrimitives.WriteSingleLittleEndian(sp[0..4], worldPos.X);
        BinaryPrimitives.WriteSingleLittleEndian(sp[4..8], worldPos.Y);
        BinaryPrimitives.WriteSingleLittleEndian(sp[8..12], worldPos.Z);
        BinaryPrimitives.WriteUInt16LittleEndian(sp[12..14], (ushort)entries.Count);
        var o = 14;
        foreach (var (idx, rot, pos) in entries)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(sp[o..], (ushort)(idx | (pos.HasValue ? 0x8000 : 0)));
            o += 2;
            BinaryPrimitives.WriteUInt32LittleEndian(sp[o..], rot);
            o += 4;
            if (pos is { } p)
            {
                BinaryPrimitives.WriteHalfLittleEndian(sp[o..], (Half)p.X);
                BinaryPrimitives.WriteHalfLittleEndian(sp[(o + 2)..], (Half)p.Y);
                BinaryPrimitives.WriteHalfLittleEndian(sp[(o + 4)..], (Half)p.Z);
                o += 6;
            }
        }
        sendQueue.TryAdd(BoneWire.Frame(contentId, mapId, world, BoneWire.PacketType.FinalBonesDelta, buf.AsSpan(0, o)));
    }

    private void SendKey(double now, Vector3 worldPos, ulong contentId, uint mapId, uint world)
    {
        lastKey = now;
        keyCount = samples.Count;
        forceKey = false;
        lastSent.Clear();
        foreach (var s in samples)
        {
            lastSent[s.Name] = (s.Rot, s.Pos);
        }

        var encoded = new List<(byte[] Name, Quaternion Rot, Vector3 Pos)>(samples.Count);
        var length = 0;
        foreach (var s in samples)
        {
            var nameBytes = Encoding.UTF8.GetBytes(s.Name);
            if (nameBytes.Length == 0 || nameBytes.Length > byte.MaxValue)
            {
                continue;
            }
            encoded.Add((nameBytes, s.Rot, s.Pos));
            length += 1 + nameBytes.Length + 16 + 12;
        }
        if (encoded.Count == 0)
        {
            return;
        }

        var payload = new byte[14 + length];
        var sp = payload.AsSpan();
        BinaryPrimitives.WriteSingleLittleEndian(sp[0..4], worldPos.X);
        BinaryPrimitives.WriteSingleLittleEndian(sp[4..8], worldPos.Y);
        BinaryPrimitives.WriteSingleLittleEndian(sp[8..12], worldPos.Z);
        BinaryPrimitives.WriteUInt16LittleEndian(sp[12..14], (ushort)encoded.Count);
        var o = 14;
        foreach (var (nameBytes, rot, pos) in encoded)
        {
            sp[o++] = (byte)nameBytes.Length;
            nameBytes.CopyTo(sp.Slice(o, nameBytes.Length));
            o += nameBytes.Length;
            BinaryPrimitives.WriteSingleLittleEndian(sp[o..], rot.X);
            BinaryPrimitives.WriteSingleLittleEndian(sp[(o + 4)..], rot.Y);
            BinaryPrimitives.WriteSingleLittleEndian(sp[(o + 8)..], rot.Z);
            BinaryPrimitives.WriteSingleLittleEndian(sp[(o + 12)..], rot.W);
            o += 16;
            BinaryPrimitives.WriteSingleLittleEndian(sp[o..], pos.X);
            BinaryPrimitives.WriteSingleLittleEndian(sp[(o + 4)..], pos.Y);
            BinaryPrimitives.WriteSingleLittleEndian(sp[(o + 8)..], pos.Z);
            o += 12;
        }
        sendQueue.TryAdd(BoneWire.Frame(contentId, mapId, world, BoneWire.PacketType.FinalBones, payload));
    }

    private void UpdateConnection()
    {
        if (!configuration.BoneSyncEnabled)
        {
            pendingSince = 0;
            if (running)
            {
                Stop();
            }
            return;
        }
        var newPort = Math.Clamp(configuration.BoneSyncPort, 1024, 65535);
        if (running && host == configuration.BoneSyncHost && port == newPort)
        {
            pendingSince = 0;
            return;
        }
        var now = Now();
        if (running)
        {
            if (pendingSince == 0)
            {
                pendingSince = now;
            }
            if (now - pendingSince < 1.0)
            {
                return;
            }
        }
        pendingSince = 0;
        Start(configuration.BoneSyncHost, newPort);
    }

    private void Start(string newHost, int newPort)
    {
        Stop();
        host = newHost;
        port = newPort;
        reconnectDelayMs = 500;
        forceKey = true;
        running = true;
        cts = new CancellationTokenSource();
        var token = cts.Token;
        sendThread = new Thread(() => SendLoop(token)) { IsBackground = true, Name = "BoneSyncSend" };
        recvThread = new Thread(() => ReceiveLoop(token)) { IsBackground = true, Name = "BoneSyncRecv" };
        sendThread.Start();
        recvThread.Start();
        logger.Info($"Bone sync started for {host}:{port}");
    }

    private void Stop()
    {
        var c = cts;
        var st = sendThread;
        var rt = recvThread;
        running = false;
        try { c?.Cancel(); } catch { }
        Disconnect();
        st?.Join(500);
        rt?.Join(500);
        c?.Dispose();
        cts = null;
        sendThread = null;
        recvThread = null;
        while (sendQueue.TryTake(out _)) { }
    }

    private void Disconnect()
    {
        lock (connLock)
        {
            try { stream?.Close(); } catch { }
            try { tcp?.Close(); } catch { }
            stream = null;
            tcp = null;
        }
    }

    private void EnsureConnected(CancellationToken token)
    {
        while (!token.IsCancellationRequested && running)
        {
            if (tcp is { Connected: true } && stream != null)
            {
                return;
            }
            var client = new TcpClient { NoDelay = true };
            Task? connect = null;
            try
            {
                connect = client.ConnectAsync(host, port);
                if (!connect.Wait(2000, token))
                {
                    throw new TimeoutException();
                }
                client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
                lock (connLock)
                {
                    tcp = client;
                    stream = client.GetStream();
                }
                while (sendQueue.TryTake(out _)) { }
                reconnectDelayMs = 500;
                forceKey = true;
                return;
            }
            catch (OperationCanceledException)
            {
                Observe(connect);
                client.Dispose();
                return;
            }
            catch
            {
                Observe(connect);
                client.Dispose();
                var end = Environment.TickCount64 + reconnectDelayMs;
                while (running && Environment.TickCount64 < end)
                {
                    Thread.Sleep(50);
                }
                reconnectDelayMs = Math.Min(reconnectDelayMs * 2, 5000);
            }
        }
    }

    private static void Observe(Task? t)
    {
        t?.ContinueWith(static x => _ = x.Exception, TaskContinuationOptions.OnlyOnFaulted);
    }

    private void SendLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested && running)
        {
            EnsureConnected(token);
            var s = stream;
            if (s == null)
            {
                continue;
            }
            try
            {
                if (!sendQueue.TryTake(out var packet, 100, token))
                {
                    var now = Now();
                    if (Volatile.Read(ref presence) is not { } p || now - lastHeartbeat < configuration.BoneSyncHeartbeat)
                    {
                        continue;
                    }
                    lastHeartbeat = now;
                    packet = BuildHeartbeat(p);
                }
                s.Write(packet, 0, packet.Length);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested || !running)
                {
                    break;
                }
                logger.Error($"Bone sync send failed, reconnecting: {ex.Message}");
                Disconnect();
            }
        }
    }

    private void DrainLoop(CancellationToken token)
    {
        var buf = new byte[65536];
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
                if (s.Read(buf, 0, buf.Length) <= 0)
                {
                    Disconnect();
                    Thread.Sleep(250);
                }
            }
            catch
            {
                if (token.IsCancellationRequested || !running)
                {
                    break;
                }
                Disconnect();
                Thread.Sleep(250);
            }
        }
    }

    private static byte[] BuildHeartbeat(Presence p)
    {
        var payload = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(0, 4), p.Pos.X);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(4, 4), p.Pos.Y);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(8, 4), p.Pos.Z);
        return BoneWire.Frame(p.ContentId, p.MapId, p.World, BoneWire.PacketType.Heartbeat, payload);
    }

    public void Dispose()
    {
        Stop();
    }
}
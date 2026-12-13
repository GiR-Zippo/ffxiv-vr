using FfxivVR;
using Silk.NET.OpenXR;
using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FfxivVr.vr.VMC;

public readonly record struct VmcBonePose(Vector3 Position, Quaternion Rotation);

public sealed class VmcBodySnapshot
{
    public static readonly VmcBodySnapshot Empty = new(
        DateTime.MinValue,
        new Dictionary<string, VmcBonePose>(StringComparer.OrdinalIgnoreCase));

    public DateTime LastPacketUtc { get; }
    public IReadOnlyDictionary<string, VmcBonePose> Bones { get; }

    public VmcBodySnapshot(DateTime lastPacketUtc, IReadOnlyDictionary<string, VmcBonePose> bones)
    {
        LastPacketUtc = lastPacketUtc;
        Bones = bones;
    }

    public bool TryGetBone(string boneName, out VmcBonePose pose) =>
        Bones.TryGetValue(boneName, out pose);
}

public sealed class VmcBodyReceiver : IDisposable
{
    private const string BonePosAddress = "/VMC/Ext/Bone/Pos";

    private readonly int _port;
    private readonly Action<string>? _logError;
    private readonly ConcurrentDictionary<string, VmcBonePose> _liveBones =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly CancellationTokenSource _cts = new();
    private UdpClient? _udpClient;
    private Task? _receiveLoopTask;
    private VmcBodySnapshot _currentSnapshot = VmcBodySnapshot.Empty;
    private bool _disposed;

    public VmcBodySnapshot CurrentSnapshot => Volatile.Read(ref _currentSnapshot);

    public VmcBodyReceiver(int port = 39539, Action<string>? logError = null)
    {
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");

        _port = port;
        _logError = logError;
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_receiveLoopTask != null)
            return;

        _udpClient = new UdpClient(new IPEndPoint(IPAddress.Any, _port));
        _receiveLoopTask = Task.Run(() => ReceiveLoopAsync(_cts.Token), _cts.Token);
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var client = _udpClient;
        if (client == null)
            return;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                UdpReceiveResult result = await client.ReceiveAsync(ct).ConfigureAwait(false);
                bool anyBoneUpdated = ParseOscPacket(result.Buffer.AsSpan());

                if (anyBoneUpdated)
                {
                    var copy = new Dictionary<string, VmcBonePose>(_liveBones, StringComparer.OrdinalIgnoreCase);
                    var nextSnapshot = new VmcBodySnapshot(DateTime.UtcNow, copy);
                    Volatile.Write(ref _currentSnapshot, nextSnapshot);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException ex) when (!ct.IsCancellationRequested)
            {
                Plugin.EarlyLogger.Debug($"VMC UDP socket error: {ex.Message}");
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Plugin.EarlyLogger.Debug($"VMC parse error: {ex.Message}");
            }
        }
    }

    private bool ParseOscPacket(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
            return false;

        int offset = 0;
        if (!TryReadOscString(data, ref offset, out string header))
            return false;

        // OSC-Bundle: "#bundle" + 8-Byte Timetag + [4-Byte ElementSize + ElementBytes]...
        if (header == "#bundle")
        {
            if (offset + 8 > data.Length)
                return false;

            offset += 8; // Timetag überspringen
            bool updated = false;

            while (offset + 4 <= data.Length)
            {
                int elementSize = BinaryPrimitives.ReadInt32BigEndian(data.Slice(offset, 4));
                offset += 4;

                if (elementSize <= 0 || offset + elementSize > data.Length)
                    break;

                updated |= ParseOscPacket(data.Slice(offset, elementSize));
                offset += elementSize;
            }

            return updated;
        }

        return ParseOscMessage(header, data, ref offset);
    }

    private bool ParseOscMessage(string address, ReadOnlySpan<byte> data, ref int offset)
    {
        if (address != BonePosAddress)
            return false;

        if (!TryReadOscString(data, ref offset, out string typeTag) || !typeTag.StartsWith(','))
            return false;

        // Erwartetes VMC /VMC/Ext/Bone/Pos Format:
        // s (BoneName), f, f, f (Pos X, Y, Z), f, f, f, f (Quat X, Y, Z, W)
        if (typeTag.Length < 8)
            return false;

        if (typeTag[1] != 's' ||
            typeTag[2] != 'f' || typeTag[3] != 'f' || typeTag[4] != 'f' ||
            typeTag[5] != 'f' || typeTag[6] != 'f' || typeTag[7] != 'f')
            return false;

        bool hasW = typeTag.Length >= 9 && typeTag[8] == 'f';

        if (!TryReadOscString(data, ref offset, out string boneName))
            return false;

        if (!TryReadSingleBigEndian(data, ref offset, out float px) ||
            !TryReadSingleBigEndian(data, ref offset, out float py) ||
            !TryReadSingleBigEndian(data, ref offset, out float pz) ||
            !TryReadSingleBigEndian(data, ref offset, out float qx) ||
            !TryReadSingleBigEndian(data, ref offset, out float qy) ||
            !TryReadSingleBigEndian(data, ref offset, out float qz))
            return false;

        float qw = 1f;
        if (hasW && !TryReadSingleBigEndian(data, ref offset, out qw))
            return false;

        if (string.IsNullOrWhiteSpace(boneName))
            return false;

        var pos = new Vector3(px, py, pz);
        var rot = new Quaternion(qx, qy, qz, qw);
        if (rot.LengthSquared() > 1e-6f)
            rot = Quaternion.Normalize(rot);
        else
            rot = Quaternion.Identity;

        _liveBones[boneName] = new VmcBonePose(pos, rot);
        return true;
    }

    private static bool TryReadOscString(ReadOnlySpan<byte> data, ref int offset, out string value)
    {
        value = string.Empty;
        if (offset >= data.Length)
            return false;

        int nullIndex = data[offset..].IndexOf((byte)0);
        if (nullIndex < 0)
            return false;

        value = Encoding.UTF8.GetString(data.Slice(offset, nullIndex));
        int totalConsumed = nullIndex + 1;

        // OSC-Strings sind auf 4-Byte-Grenzen gepaddet
        int padding = (4 - (totalConsumed % 4)) % 4;
        int nextOffset = offset + totalConsumed + padding;

        if (nextOffset > data.Length)
            return false;

        offset = nextOffset;
        return true;
    }

    private static bool TryReadSingleBigEndian(ReadOnlySpan<byte> data, ref int offset, out float value)
    {
        value = 0f;
        if (offset + 4 > data.Length)
            return false;

        int bits = BinaryPrimitives.ReadInt32BigEndian(data.Slice(offset, 4));
        offset += 4;
        value = BitConverter.Int32BitsToSingle(bits);
        return float.IsFinite(value);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _cts.Cancel();

        try
        {
            _udpClient?.Close();
            _udpClient?.Dispose();
        }
        catch
        {
        }

        try
        {
            _receiveLoopTask?.Wait(TimeSpan.FromMilliseconds(500));
        }
        catch
        {
        }

        _cts.Dispose();
    }
}

public static class VmcToBodyJointsConverter
{
    private static readonly IReadOnlyDictionary<string, BodyJointFB> VmcToJointMap =
        new Dictionary<string, BodyJointFB>(StringComparer.OrdinalIgnoreCase)
        {
            ["Hips"] = BodyJointFB.HipsFB,
            ["Spine"] = BodyJointFB.SpineMiddleFB,
            ["Chest"] = BodyJointFB.SpineUpperFB,
            ["Neck"] = BodyJointFB.NeckFB,

            ["LeftShoulder"] = BodyJointFB.LeftScapulaFB,
            ["LeftUpperArm"] = BodyJointFB.LeftArmUpperFB,
            ["LeftLowerArm"] = BodyJointFB.LeftArmLowerFB,
            ["LeftHand"] = BodyJointFB.LeftHandWristFB,

            ["LeftLittleProximal"] = BodyJointFB.LeftHandLittleProximalFB,
            ["LeftLittleIntermediate"] = BodyJointFB.LeftHandLittleIntermediateFB,
            ["LeftRingProximal"] = BodyJointFB.LeftHandRingProximalFB,
            ["LeftRingIntermediate"] = BodyJointFB.LeftHandRingIntermediateFB,
            ["LeftMiddleProximal"] = BodyJointFB.LeftHandMiddleProximalFB,
            ["LeftMiddleIntermediate"] = BodyJointFB.LeftHandMiddleIntermediateFB,
            ["LeftIndexProximal"] = BodyJointFB.LeftHandIndexProximalFB,
            ["LeftIndexIntermediate"] = BodyJointFB.LeftHandIndexIntermediateFB,
            ["LeftThumbProximal"] = BodyJointFB.LeftHandThumbProximalFB,
            ["LeftThumbDistal"] = BodyJointFB.LeftHandThumbDistalFB,

            ["RightShoulder"] = BodyJointFB.RightScapulaFB,
            ["RightUpperArm"] = BodyJointFB.RightArmUpperFB,
            ["RightLowerArm"] = BodyJointFB.RightArmLowerFB,
            ["RightHand"] = BodyJointFB.RightHandWristFB,

            ["RightLittleProximal"] = BodyJointFB.RightHandLittleProximalFB,
            ["RightLittleIntermediate"] = BodyJointFB.RightHandLittleIntermediateFB,
            ["RightRingProximal"] = BodyJointFB.RightHandRingProximalFB,
            ["RightRingIntermediate"] = BodyJointFB.RightHandRingIntermediateFB,
            ["RightMiddleProximal"] = BodyJointFB.RightHandMiddleProximalFB,
            ["RightMiddleIntermediate"] = BodyJointFB.RightHandMiddleIntermediateFB,
            ["RightIndexProximal"] = BodyJointFB.RightHandIndexProximalFB,
            ["RightIndexIntermediate"] = BodyJointFB.RightHandIndexIntermediateFB,
            ["RightThumbProximal"] = BodyJointFB.RightHandThumbProximalFB,
            ["RightThumbDistal"] = BodyJointFB.RightHandThumbDistalFB,
        };

    public static BodyJointLocationFB[] ToBodyJointLocations(this VmcBodySnapshot snapshot)
    {
        var joints = new BodyJointLocationFB[(int)BodyJointFB.CountFB];

        foreach (var (vmcBoneName, jointEnum) in VmcToJointMap)
        {
            if (!snapshot.TryGetBone(vmcBoneName, out var vmcPose))
                continue;

            int index = (int)jointEnum;
            if (index < 0 || index >= joints.Length)
                continue;

            joints[index] = CreateTrackedJoint(vmcPose);
        }

        return joints;
    }

    private static BodyJointLocationFB CreateTrackedJoint(VmcBonePose vmcPose)
    {
        var q = System.Numerics.Quaternion.Normalize(vmcPose.Rotation);

        var fixY = System.Numerics.Quaternion.CreateFromAxisAngle(
            System.Numerics.Vector3.UnitX,
            -MathF.PI * 0.25f);

        // 45° Ausgleich gegen das Lehnen nach links (bei Bedarf Vorzeichen auf -MathF.PI * 0.25f drehen)
        var fixLean = System.Numerics.Quaternion.CreateFromAxisAngle(
            System.Numerics.Vector3.UnitZ,
            -MathF.PI * 0.5f);

        var corrected = System.Numerics.Quaternion.Normalize(fixLean* q);
        var orientation = new Quaternionf(corrected.X, corrected.Y, corrected.Z, corrected.W);

        var pose = new Posef(
            position: new Vector3f(vmcPose.Position.X, vmcPose.Position.Y, vmcPose.Position.Z),
            orientation: orientation
        );

        return new BodyJointLocationFB
        {
            LocationFlags = SpaceLocationFlags.PositionValidBit
                            | SpaceLocationFlags.OrientationValidBit
                            | SpaceLocationFlags.PositionTrackedBit
                            | SpaceLocationFlags.OrientationTrackedBit,
            Pose = pose
        };
    }
}
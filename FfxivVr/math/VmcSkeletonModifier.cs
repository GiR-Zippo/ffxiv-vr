using FFXIVClientStructs.Havok.Animation.Rig;
using FfxivVr.vr.VMC;
using Silk.NET.Maths;
using System;

namespace FfxivVR;

public unsafe class VmcSkeletonModifier(SkeletonModifier skeletonModifier)
{
    public void Apply(hkaPose* pose, SkeletonStructure s, VmcBodySnapshot snap, bool arms, bool legs)
    {
        if (DateTime.UtcNow - snap.LastPacketUtc > TimeSpan.FromSeconds(0.5)) return;

        Quaternion<float> Local(string n) => snap.TryGetBone(n, out var b)
            ? new Quaternion<float>(b.Rotation.X, b.Rotation.Y, b.Rotation.Z, b.Rotation.W)
            : Quaternion<float>.Identity;

        void Set(string vmc, string name, Quaternion<float> g, Quaternion<float>? tFix = null)
        {
            if (!snap.TryGetBone(vmc, out _) || s.GetBone(name) is not Bone bone) return;
            var delta = new Quaternion<float>(g.X, -g.Y, -g.Z, g.W); // Unity -> Modellraum
            var target = delta * (tFix ?? Quaternion<float>.Identity) * s.GetReferenceModelRotation(bone);
            skeletonModifier.SetModelRotation(bone, pose, target, 1f);
        }

        // gleicht aus, falls die FFXIV-Referenzpose keine saubere T-Pose ist
        Quaternion<float> TFix(string name, string childName, float x)
        {
            if (s.GetBone(name) is not Bone bone || s.GetBone(childName) is not Bone child)
                return Quaternion<float>.Identity;
            var dir = Vector3D.Transform(child.ReferencePose.Translation.ToVector3D(), s.GetReferenceModelRotation(bone));
            return MathFactory.RotateOnto(dir, new Vector3D<float>(x, 0, 0));
        }

        // Drehung um Y entfernen, die Blickrichtung steuert das Spiel
        var hips = Local("Hips");
        hips = Quaternion<float>.Inverse(hips.GetTwist(Vector3D<float>.UnitY)) * hips;
        var spine = hips * Local("Spine");
        var chest = spine * Local("Chest");
        var upper = chest * Local("UpperChest");

        if (legs) Set("Hips", HumanBones.Waist, hips);
        Set("Spine", HumanBones.SpineA, spine);
        Set("Chest", HumanBones.SpineB, chest);
        Set("Chest", HumanBones.SpineC, upper);

        void Arm(string side, string shoulder, string arm, string fore, string hand, float x)
        {
            var sh = upper * Local(side + "Shoulder");
            var ua = sh * Local(side + "UpperArm");
            var la = ua * Local(side + "LowerArm");
            var foreFix = TFix(fore, hand, x);
            Set(side + "Shoulder", shoulder, sh);
            Set(side + "UpperArm", arm, ua, TFix(arm, fore, x));
            Set(side + "LowerArm", fore, la, foreFix);
            Set(side + "Hand", hand, la * Local(side + "Hand"), foreFix);
        }

        void Leg(string side, string thigh, string shin, string foot)
        {
            var u = hips * Local(side + "UpperLeg");
            var l = u * Local(side + "LowerLeg");
            Set(side + "UpperLeg", thigh, u);
            Set(side + "LowerLeg", shin, l);
            Set(side + "Foot", foot, l * Local(side + "Foot"));
        }

        if (arms)
        {
            Arm("Left", HumanBones.ShoulderLeft, HumanBones.ArmLeft, HumanBones.ForearmLeft, HumanBones.HandLeft, 1);
            Arm("Right", HumanBones.ShoulderRight, HumanBones.ArmRight, HumanBones.ForearmRight, HumanBones.HandRight, -1);
        }
        if (legs)
        {
            Leg("Left", HumanBones.LegLeftA, HumanBones.LegLeftB, HumanBones.LegLeftD);
            Leg("Right", HumanBones.LegRightA, HumanBones.LegRightB, HumanBones.LegRightD);
        }
    }
}
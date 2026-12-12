using FFXIVClientStructs.Havok.Animation.Rig;
using Silk.NET.Maths;
using Silk.NET.OpenXR;

namespace FfxivVR;

public unsafe class ControllerTrackingSkeletonModifier(
    SkeletonModifier skeletonModifier
)
{
    internal void Apply(hkaPose* pose, SkeletonStructure structure, Quaternion<float> skeletonRotation, Vector3D<float> head, PalmPose palmPose, Vector3D<float> origin)
    {
        skeletonModifier.ResetPoseTree(pose, structure, HumanBones.ArmLeft, b => !b.Contains(HumanBones.WeaponBoneSubstring));
        skeletonModifier.ResetPoseTree(pose, structure, HumanBones.ArmRight, b => !b.Contains(HumanBones.WeaponBoneSubstring));
        if (palmPose.LeftPalm is Posef leftController)
        {
            var wrist = ControllerToWrist(leftController, MathFactory.ZRotation(float.DegreesToRadians(90)), origin);
            skeletonModifier.UpdateArmIK(wrist, pose, structure, head, HumanBones.ArmLeft, HumanBones.ForearmLeft, HumanBones.HandLeft, skeletonRotation);
            skeletonModifier.RotateHand(wrist, HumanBones.HandLeft, HumanBones.WristLeft, structure, pose, skeletonRotation);
        }

        if (palmPose.RightPalm is Posef rightController)
        {
            var wrist = ControllerToWrist(rightController, MathFactory.ZRotation(float.DegreesToRadians(-90)), origin);
            skeletonModifier.UpdateArmIK(wrist, pose, structure, head, HumanBones.ArmRight, HumanBones.ForearmRight, HumanBones.HandRight, skeletonRotation);
            skeletonModifier.RotateHand(wrist, HumanBones.HandRight, HumanBones.WristRight, structure, pose, skeletonRotation);
        }
    }

    private Posef ControllerToWrist(Posef controller, Quaternion<float> rotation, Vector3D<float> origin)
    {
        var wristRotation = controller.Orientation.ToQuaternion() * rotation;
        var wristPosition = controller.Position.ToVector3D() - origin - Vector3D.Transform(new Vector3D<float>(0, 0, -0.08f), wristRotation);
        return new Posef(wristRotation.ToQuaternionf(), wristPosition.ToVector3f());
    }
}
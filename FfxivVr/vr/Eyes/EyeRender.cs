using Silk.NET.OpenXR;

namespace FfxivVr.vr.Eyes;

public class EyeRender(
    Eye eye,
    View view
)
{
    public Eye Eye { get; } = eye;
    public View View { get; } = view;
}
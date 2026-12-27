using UnityEngine;
using UnityEngine.Rendering;

namespace Slapball.Client
{
    /// <summary>The park's light: a low sun from behind third base, and sky-coloured shade.</summary>
    public static class SunSetup
    {
        public static void Apply(Light sun)
        {
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.87f, 0.74f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.6f;
            sun.transform.rotation = Quaternion.Euler(36f, 62f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.46f, 0.55f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.47f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.34f, 0.38f, 0.42f);
            RenderSettings.fog = false;
        }
    }
}

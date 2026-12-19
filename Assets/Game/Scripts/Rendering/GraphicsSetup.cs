using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>
    /// Builds the global HDRP volume (physically based sky, volumetric clouds + fog, SSGI, SSR, SSAO,
    /// contact shadows, ACES, bloom...) and configures the camera for TAA / DLSS.
    /// Keys: F2 toggle DLSS, F3 toggle ray-traced reflections + GI (DXR GPUs), F4 toggle clouds.
    /// </summary>
    public class GraphicsSetup : MonoBehaviour
    {
        public Volume Volume { get; private set; }
        public bool DlssActive { get; private set; }
        public bool RayTracingActive { get; private set; }
        public bool RayTracingSupported => SystemInfo.supportsRayTracing;

        HDAdditionalCameraData m_CamData;
        ScreenSpaceReflection m_SSR;
        GlobalIllumination m_SSGI;
        VolumetricClouds m_Clouds;

        public void Init(Camera cam, GameAssets assets)
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "RuntimeGlobalProfile";

            var env = profile.Add<VisualEnvironment>(true);
            env.skyType.Override((int)SkyType.PhysicallyBased);
            env.skyAmbientMode.Override(SkyAmbientMode.Dynamic);

            var sky = profile.Add<PhysicallyBasedSky>(true);
            sky.spaceEmissionTexture.Override(BuildStarCubemap());
            sky.spaceEmissionMultiplier.Override(2.5f);
            sky.aerosolDensity.Override(0.018f);   // a touch of haze

            m_Clouds = profile.Add<VolumetricClouds>(true);
            m_Clouds.enable.Override(true);
            m_Clouds.cloudPreset = VolumetricClouds.CloudPresets.Sparse;

            var fog = profile.Add<Fog>(true);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(650f);
            fog.baseHeight.Override(0f);
            fog.maximumHeight.Override(140f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(new Color(0.85f, 0.88f, 0.92f));
            fog.depthExtent.Override(160f);
            fog.anisotropy.Override(0.6f);

            var exposure = profile.Add<Exposure>(true);
            exposure.mode.Override(ExposureMode.AutomaticHistogram);
            exposure.limitMin.Override(0.5f);
            exposure.limitMax.Override(15.5f);
            exposure.compensation.Override(0.6f);
            exposure.adaptationSpeedDarkToLight.Override(2.5f);
            exposure.adaptationSpeedLightToDark.Override(1.5f);

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(.085f);
            bloom.scatter.Override(.52f);
            bloom.threshold.Override(0.9f);

            var ssao = profile.Add<ScreenSpaceAmbientOcclusion>(true);
            ssao.intensity.Override(1.05f);
            ssao.radius.Override(.85f);
            ssao.directLightingStrength.Override(0.2f);

            m_SSR = profile.Add<ScreenSpaceReflection>(true);
            m_SSR.enabled.Override(true);
            m_SSR.tracing.Override(RayCastingMode.RayMarching);
            m_SSR.usedAlgorithm.Override(ScreenSpaceReflectionAlgorithm.PBRAccumulation);

            m_SSGI = profile.Add<GlobalIllumination>(true);
            m_SSGI.enable.Override(true);
            m_SSGI.tracing.Override(RayCastingMode.RayMarching);
            m_SSGI.fullResolutionSS.Override(false);

            var contact = profile.Add<ContactShadows>(true);
            contact.enable.Override(true);
            contact.length.Override(0.25f);
            contact.opacity.Override(0.9f);

            var shadows = profile.Add<HDShadowSettings>(true);
            shadows.maxShadowDistance.Override(260f);
            shadows.cascadeShadowSplitCount.Override(4);

            var micro = profile.Add<MicroShadowing>(true);
            micro.enable.Override(true);

            // Two photographic moods blended by SetMood: a clear coastal day and an overcast,
            // green-grey downtown. CityWeather drives the blend and owns colorFilter/postExposure.
            m_Color = profile.Add<ColorAdjustments>(true);
            m_Color.postExposure.Override(0f);
            m_Balance = profile.Add<WhiteBalance>(true);
            m_Split = profile.Add<SplitToning>(true);
            m_Tones = profile.Add<ShadowsMidtonesHighlights>(true);
            m_Lift = profile.Add<LiftGammaGain>(true);
            SetMood(0f);

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.14f);
            vignette.smoothness.Override(0.45f);

            var aberration = profile.Add<ChromaticAberration>(true);
            aberration.intensity.Override(0.03f);

            var grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.06f);
            grain.response.Override(0.85f);

            // Ghosts and streaks from the sun, headlights, neon and muzzle flashes.
            var flare = profile.Add<ScreenSpaceLensFlare>(true);
            flare.intensity.Override(0.18f);
            flare.firstFlareIntensity.Override(0.6f);
            flare.secondaryFlareIntensity.Override(0.4f);
            flare.warpedFlareIntensity.Override(0.3f);
            flare.streaksIntensity.Override(0.25f);
            flare.streaksLength.Override(0.35f);

            var blur = profile.Add<MotionBlur>(true);
            blur.intensity.Override(.055f);
            blur.maximumVelocity.Override(36f);

            if (assets != null && assets.skinDiffusionProfile != null)
            {
                var list = profile.Add<DiffusionProfileList>(true);
                list.diffusionProfiles.Override(assets.foliageDiffusionProfile != null
                    ? new[] { assets.skinDiffusionProfile, assets.foliageDiffusionProfile }
                    : new[] { assets.skinDiffusionProfile });
            }

            var go = new GameObject("GlobalVolume");
            go.transform.SetParent(transform, false);
            Volume = go.AddComponent<Volume>();
            Volume.isGlobal = true;
            Volume.priority = 10;
            Volume.sharedProfile = profile;

            // ---- camera ----
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 6000f;
            cam.fieldOfView = 58f;
            m_CamData = cam.GetComponent<HDAdditionalCameraData>();
            if (m_CamData == null) m_CamData = cam.gameObject.AddComponent<HDAdditionalCameraData>();
            m_CamData.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            m_CamData.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High;
            m_CamData.allowDynamicResolution = true;
            m_CamData.allowDeepLearningSuperSampling = true;
            m_CamData.deepLearningSuperSamplingUseCustomQualitySettings = true;
            m_CamData.deepLearningSuperSamplingQuality = 2; // Quality
            m_CamData.deepLearningSuperSamplingUseCustomAttributes = true;
            m_CamData.deepLearningSuperSamplingUseOptimalSettings = true;
            m_CamData.deepLearningSuperSamplingSharpening = 0.45f;
            m_CamData.taaSharpenStrength = .4f;
            m_CamData.taaBaseBlendFactor = .81f;
            m_CamData.taaMotionVectorRejection = .3f;
            m_CamData.taaAntiHistoryRinging = true;
            m_CamData.taaSharpenMode = HDAdditionalCameraData.TAASharpenMode.ContrastAdaptiveSharpening;
            SetDlss(HDDynamicResolutionPlatformCapabilities.DLSSDetected);
        }

        ColorAdjustments m_Color;
        WhiteBalance m_Balance;
        SplitToning m_Split;
        ShadowsMidtonesHighlights m_Tones;
        LiftGammaGain m_Lift;

        /// <summary>
        /// 0 = clear coastal day (clean blues and greens, gentle warmth in the light).
        /// 1 = overcast downtown (desaturated, green-grey shade, soft contrast, lifted blacks).
        /// </summary>
        public void SetMood(float overcast)
        {
            float t = Mathf.Clamp01(overcast);
            m_Color.saturation.Override(Mathf.Lerp(4f, -22f, t));
            m_Color.contrast.Override(Mathf.Lerp(5f, 3f, t));
            m_Balance.temperature.Override(Mathf.Lerp(3f, -10f, t));
            m_Balance.tint.Override(Mathf.Lerp(0f, -9f, t));            // negative tint leans green
            m_Split.shadows.Override(Color.Lerp(new Color(.46f, .5f, .54f), new Color(.42f, .52f, .47f), t));
            m_Split.highlights.Override(Color.Lerp(new Color(.56f, .52f, .46f), new Color(.5f, .54f, .54f), t));
            m_Split.balance.Override(0f);
            m_Tones.shadows.Override(Vector4.Lerp(new Vector4(1f, 1f, 1.02f, .035f), new Vector4(.98f, 1.03f, 1f, .015f), t));
            m_Tones.highlights.Override(Vector4.Lerp(new Vector4(1.02f, 1f, .98f, 0f), new Vector4(.99f, 1.01f, 1f, -.04f), t));
            m_Lift.lift.Override(new Vector4(1f, 1f, 1f, .025f * t));   // hazy, milky blacks under cloud
        }

        public void SetDlss(bool on)
        {
            DlssActive = on && HDDynamicResolutionPlatformCapabilities.DLSSDetected;
            m_CamData.allowDynamicResolution = DlssActive;
            m_CamData.allowDeepLearningSuperSampling = DlssActive;
        }

        public void SetRayTracing(bool on)
        {
            RayTracingActive = on && RayTracingSupported;
            var mode = RayTracingActive ? RayCastingMode.RayTracing : RayCastingMode.RayMarching;
            m_SSR.tracing.Override(mode);
            m_SSGI.tracing.Override(mode);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f2Key.wasPressedThisFrame) SetDlss(!DlssActive);
            if (kb.f3Key.wasPressedThisFrame) SetRayTracing(!RayTracingActive);
            if (kb.f4Key.wasPressedThisFrame) m_Clouds.enable.Override(!m_Clouds.enable.value);
        }

        static Cubemap BuildStarCubemap()
        {
            const int size = 256;
            var cube = new Cubemap(size, TextureFormat.RGBAHalf, false) { name = "Stars" };
            var rng = new System.Random(7);
            for (int f = 0; f < 6; f++)
            {
                var px = new Color[size * size];
                for (int i = 0; i < px.Length; i++)
                {
                    double r = rng.NextDouble();
                    if (r > 0.9965)
                    {
                        float b = Mathf.Pow((float)rng.NextDouble(), 3f) * 2.5f + 0.15f;
                        float t = (float)rng.NextDouble();
                        px[i] = Color.Lerp(new Color(1f, 0.85f, 0.7f), new Color(0.75f, 0.85f, 1f), t) * b;
                    }
                    // Low city skyglow keeps the night sky and reflections legible
                    // away from the street lamps. Daylight overwhelms this term.
                    else px[i] = new Color(.022f, .036f, .066f);
                }
                cube.SetPixels(px, (CubemapFace)f);
            }
            cube.Apply(false, true);
            return cube;
        }
    }
}

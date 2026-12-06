using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using Unity.XR.Management.AndroidManifest.Editor;
using UnityEngine.XR.OpenXR;

namespace T1DCGM.EditorTools
{
    public sealed class QuestBodyTrackingBuild : OpenXRFeatureBuildHooks
    {
        public override int callbackOrder => 1;
        public override Type featureType => typeof(QuestBodyTracking);

        public static void Enable()
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            var feature = settings != null ? settings.GetFeature<QuestBodyTracking>() : null;
            if (feature == null)
            {
                var enabledByType = new Dictionary<Type, bool>();
                if (settings != null)
                    foreach (var existing in settings.GetFeatures())
                        if (existing != null) enabledByType[existing.GetType()] = existing.enabled;

                FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
                settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
                if (settings != null)
                {
                    foreach (var existing in settings.GetFeatures())
                        if (existing != null && enabledByType.TryGetValue(existing.GetType(), out bool enabled) &&
                            existing.enabled != enabled)
                        {
                            existing.enabled = enabled;
                            EditorUtility.SetDirty(existing);
                        }
                    feature = settings.GetFeature<QuestBodyTracking>();
                }
            }
            if (feature == null)
            {
                Debug.LogWarning("[T1D] Could not configure the Android OpenXR body tracking feature.");
                return;
            }
            if (feature.enabled) return;
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
        }

        protected override ManifestRequirement ProvideManifestRequirementExt() => new ManifestRequirement
        {
            SupportedXRLoaders = new HashSet<Type> { typeof(OpenXRLoader) },
            NewElements = new List<ManifestElement>
            {
                new ManifestElement
                {
                    ElementPath = new List<string> { "manifest", "uses-permission" },
                    Attributes = new Dictionary<string, string> { { "name", "com.oculus.permission.BODY_TRACKING" } }
                },
                new ManifestElement
                {
                    ElementPath = new List<string> { "manifest", "uses-feature" },
                    Attributes = new Dictionary<string, string>
                    {
                        { "name", "com.oculus.software.body_tracking" },
                        { "required", "false" }
                    }
                }
            }
        };

        protected override void OnPreprocessBuildExt(BuildReport report) { }
        protected override void OnPostGenerateGradleAndroidProjectExt(string path) { }
        protected override void OnPostprocessBuildExt(BuildReport report) { }
    }
}

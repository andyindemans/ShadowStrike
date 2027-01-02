using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Writes the hand poses and the reload motion made in ArtSource/WeaponHands.blend into the weapon prefabs and clips.
// A clip only gets the curves listed for it (hands, fingers, magazine, shell); the rest of the clip stays as it is.
public static class HandAnimationImporter
{
    private const string SourcePath = "ArtSource/WeaponHands.json";
    private const string ShapeProperty = nameof(HandTarget.shape);

    private static readonly string[] PositionChannels = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z" };
    private static readonly string[] RotationChannels = { "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w" };
    private static readonly string[] FingerChannels = { "bend.x", "bend.y", "bend.z", "spread" };
    private static readonly string[] ActiveChannels = { "m_IsActive" };

    //Source #=====================#
    [Serializable]
    private class Source
    {
        public WeaponEntry[] weapons;
    }

    [Serializable]
    private class WeaponEntry
    {
        public string prefab;
        public Hold[] holds;
        public ClipEntry[] clips;
    }

    [Serializable]
    private class Hold
    {
        public string path;
        public float[] position;
        public float[] rotation;
        public float[] shape;      // per finger bend x, y, z and spread; thumb roll last; empty for anything but a hand
    }

    [Serializable]
    private class ClipEntry
    {
        public string asset;
        public CurveEntry[] curves;
    }

    [Serializable]
    private class CurveEntry
    {
        public string path;
        public string property;    // position, rotation, active, or a field of the shape such as index or thumbRoll
        public float[] times;
        public float[] values;     // one per channel for every time
        public float[] slopes;     // empty = stepped
    }

    //Import #=====================#
    [MenuItem("ShadowStrike/Weapons/Import Hand Animations")]
    public static void Import()
    {
        var source = JsonUtility.FromJson<Source>(File.ReadAllText(SourcePath));
        int clips = 0;
        foreach (WeaponEntry weapon in source.weapons)
        {
            ImportHolds(weapon);
            foreach (ClipEntry clip in weapon.clips)
            {
                ImportClip(clip);
                clips++;
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"HandAnimationImporter: {source.weapons.Length} weapons and {clips} clips updated from {SourcePath}.");
    }

    private static void ImportHolds(WeaponEntry weapon)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(weapon.prefab);
        try
        {
            foreach (Hold hold in weapon.holds)
            {
                Transform target = root.transform.Find(hold.path);
                if (target == null) throw new InvalidDataException($"{weapon.prefab} has no '{hold.path}'.");

                target.SetLocalPositionAndRotation(
                    new Vector3(hold.position[0], hold.position[1], hold.position[2]),
                    new Quaternion(hold.rotation[0], hold.rotation[1], hold.rotation[2], hold.rotation[3]));

                if (hold.shape == null || hold.shape.Length == 0) continue;

                if (!target.TryGetComponent(out HandTarget hand)) hand = target.gameObject.AddComponent<HandTarget>();
                hand.shape = ToShape(hold.shape);
            }

            PrefabUtility.SaveAsPrefabAsset(root, weapon.prefab);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static HandShape ToShape(float[] v)
    {
        HandShape.Finger FingerAt(int i) => new HandShape.Finger { bend = new Vector3(v[i], v[i + 1], v[i + 2]), spread = v[i + 3] };

        return new HandShape
        {
            thumb = FingerAt(0),
            index = FingerAt(4),
            middle = FingerAt(8),
            ring = FingerAt(12),
            pinky = FingerAt(16),
            thumbRoll = v[20],
        };
    }

    private static void ImportClip(ClipEntry entry)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(entry.asset);
        if (clip == null) throw new FileNotFoundException($"{entry.asset} is not an animation clip.");

        var bindings = new List<EditorCurveBinding>();
        var curves = new List<AnimationCurve>();
        foreach (EditorCurveBinding old in AnimationUtility.GetCurveBindings(clip))
        {
            if (!Array.Exists(entry.curves, c => c.path == old.path)) continue;

            bindings.Add(old);
            curves.Add(null);
        }
        AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());

        bindings.Clear();
        curves.Clear();
        foreach (CurveEntry curve in entry.curves)
        {
            Type type = TypeOf(curve.property);
            string[] channels = ChannelsOf(curve.property);
            for (int c = 0; c < channels.Length; c++)
            {
                bindings.Add(EditorCurveBinding.FloatCurve(curve.path, type, channels[c]));
                curves.Add(ToCurve(curve, c, channels.Length));
            }
        }
        AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
        EditorUtility.SetDirty(clip);
    }

    private static Type TypeOf(string property)
    {
        switch (property)
        {
            case "position":
            case "rotation": return typeof(Transform);
            case "active": return typeof(GameObject);
            default: return typeof(HandTarget);
        }
    }

    private static string[] ChannelsOf(string property)
    {
        switch (property)
        {
            case "position": return PositionChannels;
            case "rotation": return RotationChannels;
            case "active": return ActiveChannels;
            case nameof(HandShape.thumbRoll): return new[] { $"{ShapeProperty}.{property}" };
            default: return Array.ConvertAll(FingerChannels, channel => $"{ShapeProperty}.{property}.{channel}");
        }
    }

    private static AnimationCurve ToCurve(CurveEntry entry, int channel, int channels)
    {
        bool stepped = entry.slopes == null || entry.slopes.Length == 0;
        var keys = new Keyframe[entry.times.Length];
        for (int k = 0; k < keys.Length; k++)
        {
            int i = k * channels + channel;
            float slope = stepped ? float.PositiveInfinity : entry.slopes[i];
            keys[k] = new Keyframe(entry.times[k], entry.values[i], slope, slope);
        }

        var curve = new AnimationCurve(keys);
        var mode = stepped ? AnimationUtility.TangentMode.Constant : AnimationUtility.TangentMode.Free;
        for (int k = 0; k < keys.Length; k++)
        {
            AnimationUtility.SetKeyBroken(curve, k, stepped);
            AnimationUtility.SetKeyLeftTangentMode(curve, k, mode);
            AnimationUtility.SetKeyRightTangentMode(curve, k, mode);
        }
        return curve;
    }
}

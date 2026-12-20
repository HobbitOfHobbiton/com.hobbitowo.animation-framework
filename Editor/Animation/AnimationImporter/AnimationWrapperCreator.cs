using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hobbitowo.Animation.Playables;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hobbitowo.Animation.Editor
{
    /// <summary>
    /// Project-view action: one <see cref="AnimationWrapper"/> per selected clip (a selected FBX = all its clips),
    /// saved next to the FBX. New wrappers and composites are copies of the project's template assets: the ones with the
    /// asset label <c>AnimationTemplate</c> (set at the bottom of the inspector). Without one they start from defaults.
    /// FBX files holding several clips can also get a <see cref="MultipleAnimationComposite"/> of their wrappers.
    /// </summary>
    public static class AnimationWrapperCreator
    {
        private const string MenuPath = "Assets/Animation/Create Animation Wrappers";
        private const string PreviewClipPrefix = "__preview__";
        private const string Log = "[AnimationWrapperCreator]";
        private const string TemplateLabel = "AnimationTemplate";

        // Auto-property backing fields: the runtime types expose private setters only.
        private const string ClipField = "<Clip>k__BackingField";
        private const string WrappersField = "animations";

        [MenuItem(MenuPath, validate = true)]
        private static bool CreateValidate() => CollectClips().Count > 0;

        [MenuItem(MenuPath)]
        private static void Create()
        {
            var clipsByFbx = CollectClips();
            if (clipsByFbx.Count == 0)
                return;

            bool createComposites = false;
            int multiClipFiles = clipsByFbx.Count(pair => pair.Value.Count > 1);
            if (multiClipFiles > 0)
            {
                int choice = EditorUtility.DisplayDialogComplex(
                    "Create Animation Wrappers",
                    $"{multiClipFiles} of the selected FBX file(s) contain several clips.\n\n" +
                    "Create a Multiple Animation Composite of the wrappers for each of them?",
                    "Create Composites", "Cancel", "Wrappers Only");
                if (choice == 1)
                    return;
                createComposites = choice == 0;
            }

            var wrapperTemplate = FindTemplate<AnimationWrapper>();
            var compositeTemplate = createComposites ? FindTemplate<MultipleAnimationComposite>() : null;

            var created = new List<Object>();
            foreach (var (fbxPath, clips) in clipsByFbx)
            {
                string folder = Path.GetDirectoryName(fbxPath)?.Replace('\\', '/');
                var wrappers = new List<AnimationWrapper>(clips.Count);
                foreach (var clip in clips)
                {
                    var wrapper = CreateFromTemplate(wrapperTemplate);
                    SetReference(wrapper, ClipField, clip);
                    wrappers.Add(Save(wrapper, folder, clip.name));
                }
                created.AddRange(wrappers);

                if (createComposites && wrappers.Count > 1)
                {
                    var composite = CreateFromTemplate(compositeTemplate);
                    SetReferenceList(composite, WrappersField, wrappers);
                    created.Add(Save(composite, folder, Path.GetFileNameWithoutExtension(fbxPath) + "_Composite"));
                }
            }
            AssetDatabase.SaveAssets();

            Selection.objects = created.ToArray();
            Debug.Log($"{Log} Created {created.Count} asset(s) from {clipsByFbx.Count} FBX file(s).");
        }

        /// <summary>Selected clips grouped by FBX, in selection order; a selected FBX contributes all its clips.</summary>
        private static Dictionary<string, List<AnimationClip>> CollectClips()
        {
            var result = new Dictionary<string, List<AnimationClip>>();
            foreach (var obj in Selection.objects)
            {
                string path = AssetDatabase.GetAssetPath(obj);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    continue;

                IEnumerable<AnimationClip> clips = obj is AnimationClip clip
                    ? new[] { clip }
                    : AssetDatabase.LoadAllAssetRepresentationsAtPath(path).OfType<AnimationClip>();

                if (!result.TryGetValue(path, out var list))
                    result[path] = list = new List<AnimationClip>();
                foreach (var c in clips)
                    if (!c.name.StartsWith(PreviewClipPrefix, StringComparison.Ordinal) && !list.Contains(c))
                        list.Add(c);
            }

            foreach (string path in result.Where(pair => pair.Value.Count == 0).Select(pair => pair.Key).ToList())
                result.Remove(path);
            return result;
        }

        private static T FindTemplate<T>() where T : ScriptableObject
        {
            foreach (string guid in AssetDatabase.FindAssets($"l:{TemplateLabel} t:{typeof(T).Name}"))
            {
                var template = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (template) return template;
            }
            Debug.Log($"{Log} No {typeof(T).Name} with the label '{TemplateLabel}': new ones start from defaults.");
            return null;
        }

        private static T CreateFromTemplate<T>(T template) where T : ScriptableObject
            => template ? Object.Instantiate(template) : ScriptableObject.CreateInstance<T>();

        private static T Save<T>(T asset, string folder, string name) where T : ScriptableObject
        {
            asset.name = name;
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{name}.asset");
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void SetReference(Object target, string field, Object value)
        {
            using var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetReferenceList<T>(Object target, string field, IReadOnlyList<T> values) where T : Object
        {
            using var so = new SerializedObject(target);
            var list = so.FindProperty(field);
            list.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

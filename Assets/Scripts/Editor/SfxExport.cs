using System.IO;
using K8sAR.Audio;
using UnityEditor;
using UnityEngine;

namespace K8sAR.EditorTools
{
    /// <summary>Writes every procedural sound effect as a WAV file, to listen to them outside the app.</summary>
    public static class SfxExport
    {
        public const string DefaultFolder = "Builds/SFX";

        [MenuItem("K8s AR/Export Sound Effects (WAV)")]
        public static void Export()
        {
            string folder = DefaultFolder;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-sfxOutput") folder = args[i + 1];

            Directory.CreateDirectory(folder);
            foreach (Sfx s in System.Enum.GetValues(typeof(Sfx)))
                File.WriteAllBytes(Path.Combine(folder, s + ".wav"), SfxSynth.ToWav(SfxSynth.Render(s)));
            Debug.Log("[K8sAR] Sound effects exported to " + Path.GetFullPath(folder));
            if (!Application.isBatchMode) EditorUtility.RevealInFinder(folder);
        }
    }
}

using UnityEditor;

public class CowboyModelImport : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (!assetPath.Contains("SpaceCowboy"))
            return;
        var importer = (ModelImporter)assetImporter;
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.animationCompression = ModelImporterAnimationCompression.Off;
    }

    void OnPreprocessAnimation()
    {
        if (!assetPath.Contains("SpaceCowboy"))
            return;
        var importer = (ModelImporter)assetImporter;
        var clips = importer.defaultClipAnimations;
        foreach (var clip in clips)
            clip.loopTime = !(clip.name.EndsWith("Land") || clip.name.EndsWith("Pickup") || clip.name.EndsWith("Eat") || clip.name.EndsWith("Bandage"));
        importer.clipAnimations = clips;
    }
}

# Spine Unity GPU instancing

[中文](README.zh-CN.md)

## Description
A unity library for spine GPU instancing animation baking and runtime (VAT - Vertex Animation Texture).\
Unity Version: 2023.2.20f1c1\
Spine Version: 4.2

## Installation
This repository is a Unity Package Manager (UPM) package. Install it through **Window > Package Manager > + > Add package from git URL...**.

Requires Unity 2023.2+ (URP 16) and Spine 4.2. Spine is not on the Unity registry, so add the Spine Git packages first:

1. Add Spine 4.2:
   - `https://github.com/EsotericSoftware/spine-runtimes.git?path=spine-csharp/src#4.2`
   - `https://github.com/EsotericSoftware/spine-runtimes.git?path=spine-unity/Assets/Spine#4.2`
2. Add this package:
   - `https://github.com/selecao13/Unity-Spine-Animation-Instancing.git` (append `#<tag-or-branch>` to pin a version)
3. Optional: import the example from Package Manager under **Spine GPU Instancing > Samples > SpineBoy Example**.

Or add them to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.esotericsoftware.spine.spine-csharp": "https://github.com/EsotericSoftware/spine-runtimes.git?path=spine-csharp/src#4.2",
    "com.esotericsoftware.spine.spine-unity": "https://github.com/EsotericSoftware/spine-runtimes.git?path=spine-unity/Assets/Spine#4.2",
    "com.selecao13.spine-instancing": "https://github.com/selecao13/Unity-Spine-Animation-Instancing.git"
  }
}
```

## Spine Features Supported
✅ Vertex Animation Texture (VAT) - vertex positions baked per frame
✅ Attachment visibility (hidden attachments shrink out through the visibility channel)
✅ Attachment Sequence (UV animation)
✅ Vertex Color animation
✅ Animation Events
✅ Animation Mixing (default mix duration is configured on the baked `SkeletonInstancingDataAsset`)
✅ Configurable baked bones (multi-select bone list in the baking window "Bake Bones" foldout; per-frame bone transforms queried by name or index via `GetBoneTransform` / `GetBoneWorldPos` / `GetBoneLocalTransform`)
✅ Physics Constraint baking (warm-up + loop closure, configurable in the baking window)
✅ Optional DepthOnly rendering (`SkeletonInstancing.forceRenderDepth`, drawn by `SpineInstancingDepthFeature`)

Anything others not support yet

## How To Use

+ Select a skeleton data asset then bake skeleton instancing data
![Bake skeleton instancing data](Doc/3b0fda9ba3fdc9f0e3a929740c24f333.png)

+ Drag baked data to hierarchy or scene window
 ![Baked data asset](Doc/image.png)
 ![Instancing data in scene](Doc/image-1.png)

+ Instances keep their own `MeshRenderer` and are batched by the engine's GPU instancing (shared material + `MaterialPropertyBlock`); no extra batch renderer is required.

+ Bone transform baking is opt-in: open the baking window and tick the bones you need under `Bake Bones` (multi-select). Nothing is baked if no bone is ticked; `SkeletonInstancingData.GetBoneCount()` returns 0 and `GetBoneTransform(boneName)` reports that the bone is not baked. Each ticked bone stores its setup-pose bind pose in `bonesData` and its per-frame local matrix (6 floats per frame) in the animation data, queried with the global frame index (`animation.frameOffset + localFrame`, e.g. `SkeletonInstancing.GetBoneTransform(boneName)` uses the current frame).

## Optional Depth Rendering
Some Spine animations change the draw order of attachments (e.g. a weapon or effect moving in front of / behind the body). In a single instanced draw call every vertex shares the same sorting order, so the attachment order cannot follow the animation — unless depth is written first and the colour pass depth-tests against it. Drawing depth before transparent instances also keeps their instanced draw order intact; otherwise other transparent objects interleaved between them break GPU instancing batches.

How to use it:

1. Select your URP Renderer asset (e.g. `UniversalRenderer`) and click **Add Renderer Feature > Spine Instancing Depth Feature** (`SpineInstancingDepthFeature`).
2. On each `SkeletonInstancing` component that needs it, enable **Force Render Depth** (`forceRenderDepth`), which sets bit 31 of the renderer's `renderingLayerMask` (`SkeletonInstancing.DepthRenderingLayerMask`). If your project uses that rendering layer bit for something else, change `DepthRenderingLayerMask` accordingly.
3. Keep the instance material's queue as it is. The feature draws the `SpineDepthOnly` pass of the `Spine/Skeleton-Instancing` shader (`ColorMask 0`, `ZWrite On`, `ZTest LEqual`, alpha clip threshold 0.8) before transparents, only for renderers whose `renderingLayerMask` has the depth bit set. This writes depth into the camera's depth buffer so the colour pass can depth-test against it.

For custom SRPs, execute an equivalent `DrawRenderers` with `ShaderTagId("SpineDepthOnly")` filtered by the same rendering layer mask.

## Notice

+ Baking data format changed to VAT (`_AnimTex` / `_VertColorTex` / `_UVTex`): assets baked by older versions must be re-baked.

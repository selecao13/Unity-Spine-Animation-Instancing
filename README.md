# Spine Unity GPU instancing

## Description
A unity library for spine GPU instancing animation baking and runtime (VAT - Vertex Animation Texture).\
Unity Version: 2023.2.20f1c1\
Spine Version: 4.2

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
![alt text](https://github.com/selecao13/Unity-Spine-Animation-Instancing/blob/master/Doc/3b0fda9ba3fdc9f0e3a929740c24f333.png)

+ Drag baked data to hierarchy or scene window
 ![alt text](https://github.com/selecao13/Unity-Spine-Animation-Instancing/blob/master/Doc/image.png)
 ![alt text](https://github.com/selecao13/Unity-Spine-Animation-Instancing/blob/master/Doc/image-1.png)

+ Instances keep their own `MeshRenderer` and are batched by the engine's GPU instancing (shared material + `MaterialPropertyBlock`); no extra batch renderer is required.

+ Bone transform baking is opt-in: open the baking window and tick the bones you need under `Bake Bones` (multi-select). Nothing is baked if no bone is ticked; `SkeletonInstancingData.GetBoneCount()` returns 0 and `GetBoneTransform(boneName)` reports that the bone is not baked. Each ticked bone stores its setup-pose bind pose in `bonesData` and its per-frame local matrix (6 floats per frame) in the animation data, queried with the global frame index (`animation.frameOffset + localFrame`, e.g. `SkeletonInstancing.GetBoneTransform(boneName)` uses the current frame).

+ Optional depth rendering: add `SpineInstancingDepthFeature` to the URP Renderer asset (Renderer Features) and enable `Force Render Depth` on the `SkeletonInstancing` components that should draw depth. The feature draws the `SpineDepthOnly` pass of the `Spine/Skeleton-Instancing` shader (alpha clip threshold 0.8) only for renderers whose `renderingLayerMask` has bit 31 set (`SkeletonInstancing.DepthRenderingLayerMask`). If your project uses that rendering layer bit for something else, change `DepthRenderingLayerMask` accordingly. For custom SRPs, execute an equivalent `DrawRenderers` with `ShaderTagId("SpineDepthOnly")` filtered by the same rendering layer mask.

## Notice
+ Baking data format changed to VAT (`_AnimTex` / `_VertColorTex` / `_UVTex`): assets baked by older versions must be re-baked.
+ Transparent instancing objects could easily break instancing because other transparent objects cause blocking during rendering.I Suggest to use opaque or alphatest for instancing objects and srp bacher for transparent obejct.Also you can use DrawMeshInstancedor batch render group to impove perfomance.

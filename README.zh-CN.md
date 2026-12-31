# Spine Unity GPU instancing 中文文档

[English](README.md)

## 说明
一个用于 Spine GPU instancing 动画烘焙与运行时的 Unity 库（VAT - Vertex Animation Texture，顶点动画纹理）。\
Unity 版本：2023.2.20f1c1\
Spine 版本：4.2

## 安装
本仓库是一个 Unity Package Manager（UPM）包，请通过 **Window > Package Manager > + > Add package from git URL...** 安装。

需要 Unity 2023.2+（URP 16）和 Spine 4.2。Spine 不在 Unity 官方源中，请先添加 Spine 的 Git 包：

1. 添加 Spine 4.2：
   - `https://github.com/EsotericSoftware/spine-runtimes.git?path=spine-csharp/src#4.2`
   - `https://github.com/EsotericSoftware/spine-runtimes.git?path=spine-unity/Assets/Spine#4.2`
2. 添加本包：
   - `https://github.com/selecao13/Unity-Spine-Animation-Instancing.git`（可在末尾加 `#<tag-or-branch>` 固定版本）
3. 可选：在 Package Manager 中 **Spine GPU Instancing > Samples > SpineBoy Example** 导入示例。

或者直接写入 `Packages/manifest.json`：

```json
{
  "dependencies": {
    "com.esotericsoftware.spine.spine-csharp": "https://github.com/EsotericSoftware/spine-runtimes.git?path=spine-csharp/src#4.2",
    "com.esotericsoftware.spine.spine-unity": "https://github.com/EsotericSoftware/spine-runtimes.git?path=spine-unity/Assets/Spine#4.2",
    "com.selecao13.spine-instancing": "https://github.com/selecao13/Unity-Spine-Animation-Instancing.git"
  }
}
```

## 支持的 Spine 特性
✅ 顶点动画纹理（VAT）——逐帧烘焙顶点位置
✅ 附件可见性（隐藏的附件通过可见性通道收缩隐藏）
✅ 附件序列帧（Attachment Sequence，UV 动画）
✅ 顶点色动画
✅ 动画事件（Animation Events）
✅ 动画混合（默认混合时长在烘焙出的 `SkeletonInstancingDataAsset` 上配置）
✅ 可配置的骨骼烘焙（在烘焙窗口的 "Bake Bones" 折叠栏中多选骨骼；逐帧骨骼变换可通过 `GetBoneTransform` / `GetBoneWorldPos` / `GetBoneLocalTransform` 按名称或索引查询）
✅ 物理约束烘焙（预热 + 循环闭合，可在烘焙窗口中配置）
✅ 可选的 DepthOnly 渲染（`SkeletonInstancing.forceRenderDepth`，由 `SpineInstancingDepthFeature` 绘制）

其他特性暂不支持

## 使用方法

+ 选中 SkeletonDataAsset，然后烘焙骨骼实例化数据
![烘焙骨骼实例化数据](Doc/3b0fda9ba3fdc9f0e3a929740c24f333.png)

+ 将烘焙好的数据拖到 Hierarchy 或 Scene 窗口
 ![烘焙出的数据资源](Doc/image.png)
 ![场景中的实例化数据](Doc/image-1.png)

+ 每个实例保留自己的 `MeshRenderer`，由引擎的 GPU instancing 合批（共享材质 + `MaterialPropertyBlock`），不需要额外的批处理渲染器。

+ 骨骼变换烘焙是可选的：打开烘焙窗口，在 `Bake Bones` 下勾选需要的骨骼（可多选）。若未勾选任何骨骼，则不烘焙骨骼数据；`SkeletonInstancingData.GetBoneCount()` 返回 0，`GetBoneTransform(boneName)` 会提示该骨骼未烘焙。每个勾选的骨骼会在 `bonesData` 中保存其 setup 姿态的 bind pose，并在动画数据中保存逐帧局部矩阵（每帧 6 个 float），通过全局帧索引查询（`animation.frameOffset + localFrame`，例如 `SkeletonInstancing.GetBoneTransform(boneName)` 使用当前帧）。

## 可选的深度渲染
有些 Spine 动画会修改 attachment 的渲染顺序（例如武器或特效移到身体前面/后面）。在合批的单个实例化 draw call 中所有顶点共享同一个排序值，attachment 的顺序无法跟随动画变化，只有先写入深度、让颜色 Pass 再做深度测试，才能保证 attachment 的渲染顺序正确。此外，先渲染 depth 还能避免透明渲染顺序打破合批：如果透明物体穿插在其他透明物体之间渲染，GPU instancing 的批次会被打断。

使用方法：

1. 选中 URP 的 Renderer 资源（如 `UniversalRenderer`），点击 **Add Renderer Feature > Spine Instancing Depth Feature**（`SpineInstancingDepthFeature`）。
2. 在需要绘制深度的 `SkeletonInstancing` 组件上勾选 **Force Render Depth**（`forceRenderDepth`），它会将渲染器的 `renderingLayerMask` 第 31 位置位（`SkeletonInstancing.DepthRenderingLayerMask`）。如果你的项目将那个渲染层位用于其他用途，请相应修改 `DepthRenderingLayerMask`。
3. 实例材质队列保持原样即可。该 Feature 会在透明物体之前绘制 `Spine/Skeleton-Instancing` 着色器的 `SpineDepthOnly` Pass（`ColorMask 0`、`ZWrite On`、`ZTest LEqual`，alpha clip 阈值 0.8），只对 `renderingLayerMask` 置了该位的渲染器生效。这样深度写入相机深度缓冲，供之后的颜色 Pass 深度测试使用。

对于自定义 SRP，请用相同的渲染层掩码，执行等价的 `DrawRenderers` 并指定 `ShaderTagId("SpineDepthOnly")`。

## 注意事项

+ 烘焙数据格式已更改为 VAT（`_AnimTex` / `_VertColorTex` / `_UVTex`）：旧版本烘焙的资源必须重新烘焙。

using Spine;
using Spine.Unity;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Spine.Instancing
{
    public class SkeletonInstancingBaker
    {
        static InstacingMeshGenerator s_instanceMeshGenerator = new InstacingMeshGenerator();

        struct SkeletonAnimationBakeData
        {
            public string animationName;
            public int frameCount;
            public int frameOffset;
            public int fps;
            public int attachmentCount;
            public int sequenceVertexCount;
            public List<Spine.Instancing.AnimationEvent> animationEvents;
            /// <summary>
            /// 烘焙骨骼逐帧矩阵（行0=(A,B,0,WorldX)，行1=(C,D,0,WorldY)），帧优先排列：
            /// index = frame * bakedBoneCount + boneIndex，长度 = frameCount * bakedBoneCount。
            /// </summary>
            public Matrix4x4[] boneMatrices;
            public int bakedBoneCount;
            public Color32[,] vertexColors;
            public Vector4[,] uvs;

            /// <summary>
            /// Index1:VertexIndex
            /// Index2:FrameIndex
            /// </summary>
            public Vector4[,] vertextBuffer;
        }

        /// <param name="slotZSpacing">相邻 slot 在烘焙网格中的 Z 间距。Spine 绘制顺序通常使用负值，让后绘制的 slot 更靠近相机。</param>
        /// <param name="bakeBoneNames">需要烘焙逐帧变换数据的骨骼名称名单（烘焙窗口多选）。为空时不烘焙任何骨骼。</param>
        public static void Bake(SkeletonDataAsset skeletonDataAsset, ExposedList<Skin> skins, int fps, bool flipX, bool flipY, string outputPath = "", bool bakePhysics = true, SkeletonInstancingPhysicsBakeSettings physicsSettings = null, float slotZSpacing = InstacingMeshGenerator.Settings.DefaultZSpacing, IReadOnlyList<string> bakeBoneNames = null)
        {
            if (skeletonDataAsset == null || skeletonDataAsset.GetSkeletonData(true) == null || skins == null || skins.Count == 0)
            {
                throw new System.Exception("Could not export Spine Skeleton because SkeletonData Asset is null or invalid!");
            }

            s_instanceMeshGenerator.settings.zSpacing = slotZSpacing;

            if (outputPath == "")
            {
                outputPath = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(skeletonDataAsset)).Replace('\\', '/') + "/Baked";
                System.IO.Directory.CreateDirectory(outputPath);
            }
            SkeletonData skeletonData = skeletonDataAsset.GetSkeletonData(true);
            var skeletonJsonName = skeletonDataAsset.skeletonJSON.name;
            var dotIndex = skeletonJsonName.LastIndexOf('.');
            var skeletonName = dotIndex >= 0 ? skeletonJsonName.Substring(0, dotIndex) : skeletonJsonName;
            var bakedBoneIndices = FindBakedBoneIndices(skeletonData, bakeBoneNames);
            foreach (Skin skin in skins)
            {
                Skeleton skeleton = new Skeleton(skeletonData) { ScaleX = flipX ? -1 : 1, ScaleY = flipY ? -1 : 1 };
                skeleton.SetSkin(skin);

                var fileName = skeletonName + "." + skin.Name;
                var skinOutputPath = outputPath + "/" + fileName;

                var needBakeVertexColor = NeedBakeVertexColor(skeletonData);
                var needBakeUV = NeedBakeUV(skeletonData);
                var meshAsset = BakeMesh(skeleton, skin, needBakeVertexColor, needBakeUV, skinOutputPath + ".mesh");
                var matAsset = BakeMaterial(skin, skinOutputPath + ".mat");
                var animationDataAsset = BakeAnimation(skeleton, skin, fps, meshAsset.vertexCount, needBakeVertexColor, needBakeUV, bakedBoneIndices, skinOutputPath + "_AnimData.bytes", bakePhysics, physicsSettings);
                var bonesData = BakeBoneData(skeleton, bakedBoneIndices);
                var instancingDataAsset = ScriptableObject.CreateInstance<SkeletonInstancingDataAsset>();
                instancingDataAsset.sharedMesh = meshAsset;
                instancingDataAsset.sharedMaterial = matAsset;
                instancingDataAsset.animationDataAsset = animationDataAsset;
                instancingDataAsset.bonesData = bonesData;
                AssetDatabase.CreateAsset(instancingDataAsset, skinOutputPath + "_InstancingData.Asset");
                AssetDatabase.Refresh();
            }
        }

        static Material BakeMaterial(Skin skin, string outputPath)
        {
            Material instancingMat = new Material(Shader.Find("Spine/Skeleton-Instancing"));
            instancingMat.enableInstancing = true;
            foreach (var skinEntry in skin.Attachments)
            {
                if (skinEntry.Attachment is IHasTextureRegion)
                {
                    var attchment = skinEntry.Attachment as IHasTextureRegion;
                    if (attchment.Region == null)
                    {
                        continue;
                    }
                    var mat = (Material)((AtlasRegion)attchment.Region).page.rendererObject;
                    instancingMat.mainTexture = mat.mainTexture;
                    break;
                }
            }
            AssetDatabase.CreateAsset(instancingMat, outputPath);
            AssetDatabase.ImportAsset(outputPath);
            AssetDatabase.Refresh();
            var matAsset = AssetDatabase.LoadAssetAtPath<Material>(outputPath);
            return matAsset;
        }

        /// <summary>
        /// 按烘焙窗口勾选的骨骼名单解析骨架中的骨骼索引（按骨架层级顺序）。未勾选返回空数组；不存在的名字给出警告。
        /// </summary>
        static int[] FindBakedBoneIndices(SkeletonData skeletonData, IReadOnlyList<string> boneNames)
        {
            if (boneNames == null || boneNames.Count == 0)
                return System.Array.Empty<int>();
            var wanted = new HashSet<string>(boneNames);
            var indices = new List<int>(boneNames.Count);
            var bones = skeletonData.Bones;
            for (int i = 0; i < bones.Count; i++)
            {
                if (wanted.Contains(bones.Items[i].Name))
                {
                    indices.Add(i);
                    wanted.Remove(bones.Items[i].Name);
                }
            }
            foreach (var missing in wanted)
                Debug.LogWarning($"[SpineInstancingBake] Bone not found in skeleton, skipped: {missing}");
            return indices.ToArray();
        }

        /// <summary>
        /// 清空物理约束的仿真状态（lastTime/remaining/偏移/速度/reset）。
        /// 注意：Skeleton.SetToSetupPose() 只会还原约束参数，不会清这些状态。
        /// 无物理约束时为空操作。
        /// </summary>
        static void ResetPhysicsConstraints(Skeleton skeleton)
        {
            var constraints = skeleton.PhysicsConstraints;
            for (int i = 0, n = constraints.Count; i < n; i++)
                constraints.Items[i].Reset();
        }

        /// <summary>把骨架恢复到「无物理偏移」的 setup 姿态，用于网格与 bind pose。</summary>
        static void ResetToUnconstrainedSetupPose(Skeleton skeleton)
        {
            skeleton.Time = 0f;
            skeleton.SetToSetupPose();
            ResetPhysicsConstraints(skeleton);
            skeleton.UpdateWorldTransform(Skeleton.Physics.Update);
        }

        /// <summary>
        /// 走一帧：先设物理时钟（PhysicsConstraintResetTimeline 在 Reset() 时读 skeleton.Time），
        /// 再以真实 lastTime 应用动画（回绕时 lastTime > time，走循环路径），最后更新世界变换。
        /// </summary>
        static void StepFrame(Skeleton s, Spine.Animation anim, float lastTime, float time, float absoluteTime, Skeleton.Physics physics)
        {
            s.Time = absoluteTime;
            anim.Apply(s, lastTime, time, false, null, 1f, MixBlend.Setup, MixDirection.In);
            s.UpdateWorldTransform(physics);
        }

        static void CaptureBoneWorldPositions(Skeleton s, float[] buffer)
        {
            var bones = s.Bones;
            for (int i = 0, n = bones.Count; i < n; i++)
            {
                var bone = bones.Items[i];
                buffer[i * 2] = bone.WorldX;
                buffer[i * 2 + 1] = bone.WorldY;
            }
        }

        static float MaxAbsDiff(float[] a, float[] b)
        {
            float max = 0f;
            for (int i = 0; i < a.Length; i++)
            {
                var d = Mathf.Abs(a[i] - b[i]);
                if (d > max) max = d;
            }
            return max;
        }

        struct WarmupResult
        {
            public float physicsBase;
            public float lastPhase;
            public int loops;
            public float residual;
        }

        /// <summary>
        /// 记录前预热：按 duration 为周期连续播放，直到相位 0 处的骨骼姿态在两轮之间收敛，
        /// 或达到 maxWarmupLoops。结束时物理时钟位于某个循环的起点（相位 0）。
        /// 无约束 / 关闭物理 / 时长为 0 时不预热。
        /// </summary>
        static WarmupResult WarmUpToPeriodic(Skeleton skeleton, Spine.Animation animation, int steps, float increment, float duration, PhysicsBakeSettings cfg)
        {
            var result = new WarmupResult { physicsBase = 0f, lastPhase = 0f };
            if (cfg == null || skeleton.PhysicsConstraints.Count == 0 || duration <= 0f || steps <= 0)
                return result;

            int min = Mathf.Max(1, cfg.minWarmupLoops);
            int max = Mathf.Max(min, cfg.maxWarmupLoops);
            var prevPose = new float[skeleton.Bones.Count * 2];
            var curPose = new float[skeleton.Bones.Count * 2];
            float physicsTime = 0f;
            float residual = float.PositiveInfinity;
            int loops = 0;
            while (loops < max)
            {
                for (int i = 0; i <= steps; i++)
                {
                    float t = i == steps ? duration : i * increment;
                    float lastTime = i == 0 ? duration : (i - 1) * increment;
                    StepFrame(skeleton, animation, lastTime, t, physicsTime + t, Skeleton.Physics.Update);
                    if (i == 0)
                        CaptureBoneWorldPositions(skeleton, curPose);
                }
                if (loops > 0)
                    residual = MaxAbsDiff(prevPose, curPose);
                SwapBuffers(ref prevPose, ref curPose);
                physicsTime += duration;
                loops++;
                if (loops >= min && residual <= cfg.convergenceEpsilon)
                    break;
            }
            result.physicsBase = physicsTime;
            result.lastPhase = duration;
            result.loops = loops;
            result.residual = residual;
            return result;
        }

        // 交换两个预热姿态缓冲（不能用元组交换：Unity 2022 默认 C# 语言版本可能不支持）。
        static void SwapBuffers(ref float[] a, ref float[] b)
        {
            var tmp = a;
            a = b;
            b = tmp;
        }

        /// <summary>
        /// 循环闭合：运行时回绕时最后一列直接硬切到第 0 列（不插值），所以令 Frame[steps] == Frame[0]。
        /// 在「物理偏移空间」做修正：O(i) = Frame[i] - U(i)（U 为无物理的参考姿态），
        /// 最后 W 列 O'(i) = O(i) + (O(0) - O(steps)) * smoothstep，保留动画本身的首尾作者姿态。
        /// </summary>
        static void ApplyLoopClosure(ref SkeletonAnimationBakeData bakeData, Vector3[] unconstrained, int steps, int rawVertexCount, PhysicsBakeSettings cfg, float warmupResidual)
        {
            int fps = Mathf.Max(1, bakeData.fps);
            int W = Mathf.Clamp(Mathf.RoundToInt(cfg.seamBlendSeconds * fps), 1, Mathf.Max(1, steps));
            int start = steps - W + 1;
            float worst = 0f;

            for (int v = 0; v < rawVertexCount; v++)
            {
                Vector3 c0 = bakeData.vertextBuffer[v, 0];
                Vector3 cD = bakeData.vertextBuffer[v, steps];
                Vector3 o0 = c0 - unconstrained[(long)0 * rawVertexCount + v];
                Vector3 oD = cD - unconstrained[(long)steps * rawVertexCount + v];
                Vector3 delta = o0 - oD;
                float mag = delta.magnitude;
                if (mag > worst) worst = mag;

                for (int i = start; i <= steps; i++)
                {
                    float x = (i - (start - 1)) / (float)W;
                    float w = x * x * (3f - 2f * x);
                    Vector4 c = bakeData.vertextBuffer[v, i];
                    Vector3 u = unconstrained[(long)i * rawVertexCount + v];
                    Vector3 o = new Vector3(c.x, c.y, c.z) - u + delta * w;
                    // w 分量是可见性，不参与修正
                    bakeData.vertextBuffer[v, i] = new Vector4(u.x + o.x, u.y + o.y, u.z + o.z, c.w);
                }
            }

            if (bakeData.boneMatrices != null && bakeData.bakedBoneCount > 0 && steps < bakeData.frameCount)
            {
                int boneCount = bakeData.bakedBoneCount;
                for (int b = 0; b < boneCount; b++)
                    bakeData.boneMatrices[steps * boneCount + b] = bakeData.boneMatrices[b];
            }

            if (cfg.logDiagnostics)
            {
                if (worst > cfg.maxCorrectionDistance)
                    Debug.LogWarning($"[SpineInstancingBake] {bakeData.animationName}: 循环闭合修正量 {worst:F3} 超过 {cfg.maxCorrectionDistance}，物理振幅较大，建议缩短物理 step 或降低强度。");
                else
                    Debug.Log($"[SpineInstancingBake] {bakeData.animationName}: 预热后残余 {warmupResidual:F4}，循环闭合修正量 {worst:F4}（窗口 {W} 帧）。");
            }
        }

        static BoneData[] BakeBoneData(Skeleton skeleton, int[] bakedBoneIndices)
        {
            ResetToUnconstrainedSetupPose(skeleton);

            if (bakedBoneIndices == null || bakedBoneIndices.Length == 0)
                return new BoneData[0];

            var result = new BoneData[bakedBoneIndices.Length];
            for (int i = 0; i < bakedBoneIndices.Length; i++)
            {
                var bone = skeleton.Bones.Items[bakedBoneIndices[i]];
                Matrix4x4 localToWorld = new Matrix4x4();
                localToWorld.SetRow(0, new Vector4(bone.A, bone.B, 0, bone.WorldX));
                localToWorld.SetRow(1, new Vector4(bone.C, bone.D, 0, bone.WorldY));
                localToWorld.SetRow(2, new Vector4(0, 0, 1, 0));
                localToWorld.SetRow(3, new Vector4(0, 0, 0, 1));

                result[i] = new BoneData()
                {
                    name = bone.Data.Name,
                    index = i,
                    bindPose = localToWorld,
                    length = bone.Data.Length,
                };
            }
            return result;
        }

        static Mesh BakeMesh(Skeleton skeleton, Skin skin, bool bakeColor, bool bakeSquence, string outputPath)
        {
            ResetToUnconstrainedSetupPose(skeleton);

            s_instanceMeshGenerator.Begin();
            s_instanceMeshGenerator.BuildMeshWithArrays(skeleton, skin, bakeColor, bakeSquence);

            Mesh bakeMesh = new Mesh();
            s_instanceMeshGenerator.FillMeshData(bakeMesh);
            AssetDatabase.CreateAsset(bakeMesh, outputPath);
            AssetDatabase.ImportAsset(outputPath);
            AssetDatabase.Refresh();

            var meshAsset = AssetDatabase.LoadAssetAtPath<Mesh>(outputPath);
            return meshAsset;
        }

        static TextAsset BakeAnimation(Skeleton skeleton, Skin skin, int fps, int rawVertexCount, bool bakeVertexColor, bool bakeUV, int[] bakedBoneIndices, string outputPath, bool bakePhysics = true, SkeletonInstancingPhysicsBakeSettings physicsSettings = null)
        {
            // 无物理偏移的参考骨架：用于循环闭合时分离「动画作者姿态」和「物理偏移」
            Skeleton reference = null;
            if (bakePhysics && skeleton.PhysicsConstraints.Count > 0)
            {
                reference = new Skeleton(skeleton.Data) { ScaleX = skeleton.ScaleX, ScaleY = skeleton.ScaleY };
                reference.SetSkin(skin);
            }
            SkeletonAnimationBakeData[] bakeDatas = new SkeletonAnimationBakeData[skeleton.Data.Animations.Count];
            for (int i = 0; i < skeleton.Data.Animations.Count; i++)
            {
                var anim = skeleton.Data.Animations.Items[i];
                var settings = physicsSettings != null ? physicsSettings.For(anim.Name) : new PhysicsBakeSettings();
                var bakeData = BakeAnimation(skeleton, skin, anim, fps, rawVertexCount, bakeVertexColor, bakeUV, bakedBoneIndices, bakePhysics, reference, settings);
                bakeDatas[i] = bakeData;
            }
            var vertextAnimTex = BuildVertextAnimationTexture(bakeDatas, rawVertexCount);

            // 计算 frameOffset：每个动画的偏移 = 前面所有动画的 frameCount 之和
            int frameOffsetAccum = 0;
            for (int i = 0; i < bakeDatas.Length; i++)
            {
                bakeDatas[i].frameOffset = frameOffsetAccum;
                frameOffsetAccum += bakeDatas[i].frameCount;
            }

            FileStream file = File.Open(outputPath, FileMode.Create);
            BinaryWriter writer = new BinaryWriter(file);
            writer.Write(bakeDatas.Length);
            foreach (var bakeData in bakeDatas)
            {
                writer.Write(bakeData.animationName);
                writer.Write(bakeData.frameOffset);
                writer.Write(bakeData.frameCount);
                writer.Write(bakeData.fps);

                writer.Write(bakeData.animationEvents.Count);
                foreach (var e in bakeData.animationEvents)
                {
                    writer.Write(e.time);
                    writer.Write(e.name);
                    writer.Write(e.intValue);
                    writer.Write(e.floatValue);
                    if (!string.IsNullOrEmpty(e.stringValue))
                    {
                        writer.Write(true);
                        writer.Write(e.stringValue);
                    }
                    else
                    {
                        writer.Write(false);
                    }
                }
            }
            var bytes = vertextAnimTex.GetRawTextureData();
            writer.Write(vertextAnimTex.width);
            writer.Write(vertextAnimTex.height);
            writer.Write(bytes.Length);
            writer.Write(bytes);

            // 烘焙骨骼数据（可多选）：int boneCount；若 > 0：逐骨骼 name + length；int totalFrameCount；
            // 逐帧逐骨骼 6 float (a,b,worldX,c,d,worldY)
            int bakedBoneCount = bakedBoneIndices != null ? bakedBoneIndices.Length : 0;
            writer.Write(bakedBoneCount);
            if (bakedBoneCount > 0)
            {
                for (int b = 0; b < bakedBoneCount; b++)
                {
                    var boneData = skeleton.Bones.Items[bakedBoneIndices[b]].Data;
                    writer.Write(boneData.Name);
                    writer.Write(boneData.Length);
                }
                int totalFrameCount = 0;
                for (int i = 0; i < bakeDatas.Length; i++)
                {
                    totalFrameCount += bakeDatas[i].frameCount;
                }
                writer.Write(totalFrameCount);
                for (int i = 0; i < bakeDatas.Length; i++)
                {
                    var matrices = bakeDatas[i].boneMatrices;
                    for (int f = 0; f < bakeDatas[i].frameCount; f++)
                    {
                        for (int b = 0; b < bakedBoneCount; b++)
                        {
                            var m = matrices[f * bakedBoneCount + b];
                            writer.Write(m.m00); // a
                            writer.Write(m.m01); // b
                            writer.Write(m.m03); // worldX
                            writer.Write(m.m10); // c
                            writer.Write(m.m11); // d
                            writer.Write(m.m13); // worldY
                        }
                    }
                }
            }

            // 没有任何顶点色可烘时不写顶点色段，运行时 hasVertexColorAnim = false
            var vertexColorAnimTex = bakeVertexColor ? BuildVertexColorAnimationTexture(bakeDatas) : null;
            var writeVertexColor = vertexColorAnimTex != null;
            writer.Write(writeVertexColor);

            if (writeVertexColor)
            {
                bytes = vertexColorAnimTex.GetRawTextureData();
                writer.Write(vertexColorAnimTex.width);
                writer.Write(vertexColorAnimTex.height);
                writer.Write(bytes.Length);
                writer.Write(bytes);
            }

            writer.Write(bakeUV);
            if (bakeUV)
            {
                var uvTex = BuildUVAnimationTexture(bakeDatas);
                bytes = uvTex.GetRawTextureData();
                writer.Write(uvTex.width);
                writer.Write(uvTex.height);
                writer.Write(bytes.Length);
                writer.Write(bytes);
            }
            file.Close();
            AssetDatabase.ImportAsset(outputPath);
            AssetDatabase.Refresh();
            var animTextAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(outputPath);
            return animTextAsset;
        }

        static void BakeAnimationEvent(Skeleton skeleton, Spine.Animation spineAnim, out List<Spine.Instancing.AnimationEvent> eventList)
        {
            eventList = new List<Spine.Instancing.AnimationEvent>();

            var timelines = spineAnim.Timelines;
            foreach (var t in timelines)
            {
                if (t is EventTimeline)
                {
                    var eventTimeline = t as EventTimeline;
                    float[] frames = eventTimeline.Frames;
                    Event[] events = eventTimeline.Events;
                    for (int j = 0, n = frames.Length; j < n; j++)
                    {
                        var time = frames[j];
                        Event spineEvent = events[j];
                        string eventName = spineEvent.Data.Name;
                        var bakedAnimEvent = new Spine.Instancing.AnimationEvent
                        (
                            time: time,
                            name: eventName,
                            intValue: spineEvent.Data.Int,
                            floatValue: spineEvent.Data.Float,
                            stringValue: spineEvent.Data.String
                        );
                        eventList.Add(bakedAnimEvent);
                    }
                }
            }
        }

        static SkeletonAnimationBakeData BakeAnimation(Skeleton skeleton, Skin skin,
            Spine.Animation animation, int fps, int rawVertexCount,
            bool bakeVertexColor = false, bool bakeUV = false, int[] bakedBoneIndices = null, bool bakePhysics = true,
            Skeleton reference = null, PhysicsBakeSettings settings = null)
        {
            if (settings == null)
                settings = new PhysicsBakeSettings();
            skeleton.SetToSetupPose();
            skeleton.Time = 0f;
            ResetPhysicsConstraints(skeleton);
            // 关闭物理烘焙时物理约束不参与
            Skeleton.Physics physics = bakePhysics ? Skeleton.Physics.Update : Skeleton.Physics.None;
            bool usePhysics = bakePhysics && skeleton.PhysicsConstraints.Count > 0;
            bool closeLoop = usePhysics && settings.enableLoopClosure;
            // 参考骨架必须只做无物理更新，关闭物理时它就是主骨架自己的「未受物理影响」版本
            if (reference != null)
            {
                reference.SetToSetupPose();
                reference.Time = 0f;
                ResetPhysicsConstraints(reference);
            }
            float duration = animation.Duration;
            float bakeInscrement = 1.0f / fps;
            int steps = Mathf.CeilToInt(duration * fps);

            // 记录前自适应预热：物理时钟按 duration 周期连续播放，直到相位 0 的姿态收敛（或达到 maxWarmupLoops）
            var warmup = WarmUpToPeriodic(skeleton, animation, steps, bakeInscrement, duration, usePhysics ? settings : null);
            float physicsBase = warmup.physicsBase;
            float previousTime = warmup.lastPhase; // i == 0 时 lastTime = duration，模拟循环回绕

            // 循环闭合需要的无物理参考姿态（只在首列和末尾窗口列构建）
            int closureWindow = Mathf.Clamp(Mathf.RoundToInt(settings.seamBlendSeconds * fps), 1, Mathf.Max(1, steps));
            Vector3[] unconstrained = closeLoop ? new Vector3[(long)rawVertexCount * (steps + 1)] : null;
            bool referenceBuilt = false;

            SkeletonAnimationBakeData bakeData = new SkeletonAnimationBakeData();
            bakeData.fps = fps;
            bakeData.animationName = animation.Name;
            bakeData.frameCount = steps + 1;
            int bakedBoneCount = bakedBoneIndices != null ? bakedBoneIndices.Length : 0;
            bakeData.bakedBoneCount = bakedBoneCount;
            bakeData.boneMatrices = bakedBoneCount > 0 ? new Matrix4x4[(steps + 1) * bakedBoneCount] : null;
            bakeData.vertextBuffer = new Vector4[rawVertexCount, steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float currentTime;
                if (i == 0)
                    currentTime = 0f;
                else if (i == steps)
                    currentTime = duration;
                else
                    currentTime = i / (float)fps; // steps = ceil(duration*fps)，因此 i < steps 时一定 < duration，不会越过末帧

                // 先设物理时钟再 Apply：PhysicsConstraintResetTimeline 在 Reset() 时读取 skeleton.Time
                StepFrame(skeleton, animation, previousTime, currentTime, physicsBase + currentTime, physics);
                previousTime = currentTime;

                // 记录勾选的烘焙骨骼
                for (int b = 0; b < bakedBoneCount; b++)
                {
                    var bone = skeleton.Bones.Items[bakedBoneIndices[b]];
                    Matrix4x4 transform = new Matrix4x4();
                    transform.SetRow(0, new Vector4(bone.A, bone.B, 0, bone.WorldX));
                    transform.SetRow(1, new Vector4(bone.C, bone.D, 0, bone.WorldY));
                    transform.SetRow(2, new Vector4(0, 0, 1, 0));
                    transform.SetRow(3, new Vector4(0, 0, 0, 1));
                    bakeData.boneMatrices[i * bakedBoneCount + b] = transform;
                }

                s_instanceMeshGenerator.Begin();
                s_instanceMeshGenerator.BuildMeshWithArrays(skeleton, skin, bakeVertexColor, bakeUV);
                var visibleBuffer = s_instanceMeshGenerator.GetVisibleBuffer();
                var vertexBuffer = s_instanceMeshGenerator.GetVertexBuffer();
                for (int v = 0; v < rawVertexCount; v++)
                {
                    bakeData.vertextBuffer[v, i] = new Vector4(vertexBuffer[v].x, vertexBuffer[v].y, vertexBuffer[v].z, visibleBuffer[v]);
                }

                if (bakeVertexColor)
                {
                    if (bakeData.vertexColors == null)
                    {
                        var attachmentCount = s_instanceMeshGenerator.GetBakedAttachmentCount();
                        bakeData.attachmentCount = attachmentCount;
                        bakeData.vertexColors = new Color32[attachmentCount, bakeData.frameCount];
                    }

                    var uv2Buffer = s_instanceMeshGenerator.GetUV2Buffer();
                    var colorBuffer = s_instanceMeshGenerator.GetVertextColorBuffer();

                    for (int v = 0; v < colorBuffer.Length; v++)
                    {
                        var vertexColorFetchIndex = (int)uv2Buffer[v].x;
                        bakeData.vertexColors[vertexColorFetchIndex, i] = colorBuffer[v];
                    }
                }

                if (bakeUV)
                {
                    if (bakeData.uvs == null)
                    {
                        var sequenceVertexCount = s_instanceMeshGenerator.GetBakedSqeuenceVertexCount();
                        bakeData.sequenceVertexCount = sequenceVertexCount;
                        bakeData.uvs = new Vector4[sequenceVertexCount, bakeData.frameCount];
                    }
                    var uv2Buffer = s_instanceMeshGenerator.GetUV2Buffer();
                    var uvBuffer = s_instanceMeshGenerator.GetUVBuffer();
                    vertexBuffer = s_instanceMeshGenerator.GetVertexBuffer();
                    for (int v = 0; v < uvBuffer.Length; v++)
                    {
                        var sequenceIndex = (int)uv2Buffer[v].y;
                        if (sequenceIndex > 0)
                        {
                            ref var bakeUVData = ref bakeData.uvs[sequenceIndex, i];
                            var uv = uvBuffer[v];
                            var vertex = vertexBuffer[v];
                            bakeUVData.x = uv.x;
                            bakeUVData.y = uv.y;
                            //sequece will cause offset change
                            bakeUVData.z = vertex.x;
                            bakeUVData.w = vertex.y;
                        }
                    }
                }

                // 参考骨架：同一动画、无物理，得到「无物理偏移」的姿态
                if (closeLoop && (i == 0 || i >= steps - closureWindow + 1))
                {
                    float referenceLastTime = i == 0 ? duration : previousTime;
                    StepFrame(reference, animation, referenceLastTime, currentTime, physicsBase + currentTime, Skeleton.Physics.None);
                    s_instanceMeshGenerator.Begin();
                    s_instanceMeshGenerator.BuildMeshWithArrays(reference, skin, false, false);
                    var referenceVertices = s_instanceMeshGenerator.VertexBuffer;
                    if (!referenceBuilt)
                    {
                        referenceBuilt = true;
                        Debug.Assert(referenceVertices.Count == rawVertexCount, $"[SpineInstancingBake] {animation.Name}: 参考骨架顶点数 {referenceVertices.Count} 与 {rawVertexCount} 不一致");
                    }
                    long columnOffset = (long)i * rawVertexCount;
                    for (int v = 0, n = Mathf.Min(referenceVertices.Count, rawVertexCount); v < n; v++)
                        unconstrained[columnOffset + v] = referenceVertices[v];
                }
            }

            if (closeLoop)
                ApplyLoopClosure(ref bakeData, unconstrained, steps, rawVertexCount, settings, warmup.residual);

            BakeAnimationEvent(skeleton, animation, out bakeData.animationEvents);
            return bakeData;
        }

        static Texture2D BuildVertextAnimationTexture(SkeletonAnimationBakeData[] bakeDatas, int vertexCount)
        {
            var textureHeight = vertexCount;
            var textureWidth = 0;
            for (int i = 0; i < bakeDatas.Length; i++)
            {
                textureWidth += bakeDatas[i].frameCount;
            }
            Texture2D vertextAnimTexture = new Texture2D(textureWidth, textureHeight, TextureFormat.RGBAHalf, false);
            Color[,] textureData = new Color[textureHeight, textureWidth];
            int frameOffset = 0;
            for (int i = 0; i < bakeDatas.Length; i++)
            {
                ref var bakeData = ref bakeDatas[i];
                for (int v = 0; v < textureHeight; v++)
                {
                    for (int k = 0; k < bakeData.frameCount; k++)
                    {
                        textureData[v, frameOffset + k] = bakeData.vertextBuffer[v, k];
                    }
                }
                frameOffset += bakeData.frameCount;
            }
            for (int i = 0; i < textureWidth; i++)
            {
                for (int j = 0; j < textureHeight; j++)
                {
                    vertextAnimTexture.SetPixel(i, j, textureData[j, i]);
                }
            }
            vertextAnimTexture.Apply();
            return vertextAnimTexture;
        }

        static Texture2D BuildVertexColorAnimationTexture(SkeletonAnimationBakeData[] bakeDatas)
        {
            var texHeight = 0;
            var texWidth = 0;
            for (int i = 0; i < bakeDatas.Length; i++)
            {
                var bakeData = bakeDatas[i];
                texWidth += bakeData.frameCount;
                texHeight = bakeData.attachmentCount;
            }
            // 皮肤没有任何附件时没有顶点色可烘：此时不写顶点色数据，避免生成 0 高度的纹理
            if (texHeight <= 0)
                return null;
            Texture2D colorTexture = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, false);
            Color32[,] textureData = new Color32[texWidth, texHeight];
            int frameOffset = 0;
            for (int i = 0; i < bakeDatas.Length; i++)
            {
                var bakeData = bakeDatas[i];
                for (int j = 0; j < texHeight; j++)
                {
                    for (int k = 0, offset = frameOffset; k < bakeData.frameCount; k++, offset++)
                    {
                        textureData[offset, j] = bakeData.vertexColors[j, k];  // j = 23  k = 0
                    }
                }
                frameOffset += bakeData.frameCount;
            };
            for (int w = 0; w < texWidth; w++)
            {
                for (int h = 0; h < texHeight; h++)
                {
                    colorTexture.SetPixel(w, h, textureData[w, h]);
                }
            }
            colorTexture.Apply();
            EditorUtility.CompressTexture(colorTexture, TextureFormat.ASTC_4x4, TextureCompressionQuality.Best);
            return colorTexture;
        }

        static Texture2D BuildUVAnimationTexture(SkeletonAnimationBakeData[] bakeDatas)
        {
            var texHeight = 0;
            var texWidth = 0;
            for (int i = 0; i < bakeDatas.Length; i++)
            {
                var bakeData = bakeDatas[i];
                texWidth += bakeData.frameCount;
                texHeight = bakeData.sequenceVertexCount;
            }
            Texture2D uvTexture = new Texture2D(texWidth, texHeight, TextureFormat.RGBAHalf, false);
            Color[,] textureData = new Color[texWidth, texHeight];
            int frameOffset = 0;
            for (int i = 0; i < bakeDatas.Length; i++)
            {
                var bakeData = bakeDatas[i];
                for (int j = 0; j < texHeight; j++)
                {
                    for (int k = 0, offset = frameOffset; k < bakeData.frameCount; k++, offset++)
                    {
                        textureData[offset, j] = bakeData.uvs[j, k];
                    }
                }
                frameOffset += bakeData.frameCount;
            };
            for (int w = 0; w < texWidth; w++)
            {
                for (int h = 0; h < texHeight; h++)
                {
                    uvTexture.SetPixel(w, h, textureData[w, h]);
                }
            }
            uvTexture.Apply();
            return uvTexture;
        }

        static bool NeedBakeVertexColor(SkeletonData skeletonData)
        {
            foreach (var animation in skeletonData.Animations)
            {
                foreach (var timeline in animation.Timelines)
                {
                    if (timeline is RGBTimeline || timeline is RGBATimeline ||
                        timeline is RGB2Timeline || timeline is RGBA2Timeline ||
                        timeline is AlphaTimeline)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        static bool NeedBakeUV(SkeletonData skeletonData)
        {
            foreach (var animation in skeletonData.Animations)
            {
                foreach (var timeline in animation.Timelines)
                {
                    if (timeline is SequenceTimeline)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}

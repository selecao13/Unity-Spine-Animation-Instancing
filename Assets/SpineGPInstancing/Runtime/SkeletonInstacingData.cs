using UnityEngine;
using System.IO;
using Animation = Spine.Instancing.Animation;

namespace Spine.Instancing
{
    public struct InstancingAnimationInfo
    {
        public string animationName;
        public int frameOffset;
        public int frameCount;
        public int fps;
        public bool IsValid => frameCount > 0 && fps > 0;
    }

    public class SkeletonInstancingData
    {
        readonly static int ANIM_TEX = Shader.PropertyToID("_AnimTex");
        readonly static int VERTEX_COLOR_TEX = Shader.PropertyToID("_VertColorTex");
        readonly static int UV_TEX = Shader.PropertyToID("_UVTex");

        public string name { get; private set; }
        public Texture2D vertextAnimTexture { get; private set; }
        public Texture2D vertexColorTexture { get; private set; }
        public bool hasVertexColorAnim { get; private set; }
        public Texture2D uvTexture { get; private set; }
        public bool hasUVAnim { get; private set; }
        public Material sharedMaterial { get; private set; }
        public Mesh sharedMesh { get; private set; }

        public Animation[] animations;

        /// <summary>
        /// attack 骨骼每帧矩阵，按动画顺序连续排列。
        /// 通过 Animation.frameOffset + localFrame 索引。
        /// </summary>
        public Matrix4x4[] attackBoneMatrices { get; private set; }
        public bool hasAttackBone { get; private set; }

        public BoneData[] bonesData { get; private set; }

        private bool m_Disposed;

        public SkeletonInstancingData(SkeletonInstancingDataAsset dataAsset)
        {
            try
            {
                name = dataAsset.name;
                InitAnimationData(dataAsset.animationDataAsset.bytes);
                sharedMaterial = dataAsset.sharedMaterial;
                sharedMesh = dataAsset.sharedMesh;
                bonesData = dataAsset.bonesData;
                sharedMaterial.SetTexture(ANIM_TEX, vertextAnimTexture);
                sharedMaterial.enableInstancing = true;
                sharedMaterial.DisableKeyword("_VERTEX_COLOR_ANIM");
                sharedMaterial.DisableKeyword("_UV_ANIM");
                if (hasVertexColorAnim)
                {
                    sharedMaterial.SetTexture(VERTEX_COLOR_TEX, vertexColorTexture);
                    sharedMaterial.EnableKeyword("_VERTEX_COLOR_ANIM");
                }

                if (hasUVAnim)
                {
                    sharedMaterial.SetTexture(UV_TEX, uvTexture);
                    sharedMaterial.EnableKeyword("_UV_ANIM");
                }
            }
            catch
            {
                DisposeOwnedResources();
                throw;
            }
        }

        // 只由所属 DataAsset 在资源销毁时调用，不以组件隐藏/入池作为释放时机。
        internal void DisposeOwnedResources()
        {
            if (m_Disposed)
                return;
            m_Disposed = true;

            ClearOwnedTextureBinding(ANIM_TEX, vertextAnimTexture);
            ClearOwnedTextureBinding(VERTEX_COLOR_TEX, vertexColorTexture);
            ClearOwnedTextureBinding(UV_TEX, uvTexture);
            DestroyOwnedTexture(vertextAnimTexture);
            DestroyOwnedTexture(vertexColorTexture);
            DestroyOwnedTexture(uvTexture);
            vertextAnimTexture = null;
            vertexColorTexture = null;
            uvTexture = null;
            sharedMaterial = null;
            sharedMesh = null;
            animations = null;
            attackBoneMatrices = null;
            bonesData = null;
        }

        private void ClearOwnedTextureBinding(int propertyId, Texture2D texture)
        {
            // 新一代数据可能已绑定同一个导入材质，不能清掉它的纹理。
            if (sharedMaterial != null && texture != null && sharedMaterial.GetTexture(propertyId) == texture)
                sharedMaterial.SetTexture(propertyId, null);
        }

        private static void DestroyOwnedTexture(Texture2D texture)
        {
            if (texture == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(texture);
            else
                UnityEngine.Object.DestroyImmediate(texture);
        }

        private void InitAnimationData(byte[] buffer)
        {
            using var reader = new BinaryReader(new MemoryStream(buffer));
            var animationCount = reader.ReadInt32();
            animations = new Animation[animationCount];
            for (int i = 0; i < animationCount; i++)
            {
                var animName = reader.ReadString();
                var frameOffset = reader.ReadInt32();
                var frameCount = reader.ReadInt32();
                var fps = reader.ReadInt32();
                var eventCount = reader.ReadInt32();
                AnimationEvent[] events = null;
                if (eventCount > 0)
                {
                    events = new AnimationEvent[eventCount];
                    for (int j = 0; j < eventCount; j++)
                    {
                        var time = reader.ReadSingle();
                        var name = reader.ReadString();
                        var intValue = reader.ReadInt32();
                        var floatValue = reader.ReadSingle();
                        bool hasStringValue = reader.ReadBoolean();
                        string stringValue = null;
                        if (hasStringValue)
                        {
                            stringValue = reader.ReadString();
                        }
                        events[j] = new AnimationEvent(time, name, intValue, floatValue, stringValue);
                    }
                }
                animations[i] = new Animation(animName, fps, frameOffset, frameCount, events);
            }

            var readTextureWidth = reader.ReadInt32();
            var readTextureHeight = reader.ReadInt32();
            var byteLength = reader.ReadInt32();
            var vertextData = reader.ReadBytes(byteLength);
            vertextAnimTexture = new Texture2D(readTextureWidth, readTextureHeight, TextureFormat.RGBAHalf, false);
            vertextAnimTexture.LoadRawTextureData(vertextData);
            vertextAnimTexture.filterMode = FilterMode.Point;
            vertextAnimTexture.Apply();

            // attack 骨骼数据：6 float/帧 (a,b,worldX,c,d,worldY) → 直接还原为 Matrix4x4
            hasAttackBone = reader.ReadBoolean();
            if (hasAttackBone)
            {
                var totalFrameCount = reader.ReadInt32();
                var maxExpectedFrames = 0;
                for (int i = 0; i < animations.Length; i++)
                {
                    maxExpectedFrames += animations[i].frameCount;
                }
                if (totalFrameCount <= 0 || totalFrameCount > maxExpectedFrames)
                {
                    Debug.LogError($"[SkeletonInstancingData] {name} Invalid totalFrameCount={totalFrameCount}, expected max={maxExpectedFrames}. The asset may need re-baking.");
                    hasAttackBone = false;
                }
                else
                {
                    attackBoneMatrices = new Matrix4x4[totalFrameCount];
                    for (int i = 0; i < totalFrameCount; i++)
                    {
                        float a = reader.ReadSingle();
                        float b = reader.ReadSingle();
                        float worldX = reader.ReadSingle();
                        float c = reader.ReadSingle();
                        float d = reader.ReadSingle();
                        float worldY = reader.ReadSingle();
                        attackBoneMatrices[i] = new Matrix4x4(
                            new Vector4(a, c, 0, 0),
                            new Vector4(b, d, 0, 0),
                            new Vector4(0, 0, 1, 0),
                            new Vector4(worldX, worldY, 0, 1)
                        );
                    }
                }
            }

            hasVertexColorAnim = reader.ReadBoolean();
            if (hasVertexColorAnim)
            {
                readTextureWidth = reader.ReadInt32();
                readTextureHeight = reader.ReadInt32();
                byteLength = reader.ReadInt32();
                var vertexColorData = reader.ReadBytes(byteLength);
                vertexColorTexture = new Texture2D(readTextureWidth, readTextureHeight, TextureFormat.ASTC_4x4, false);
                vertexColorTexture.LoadRawTextureData(vertexColorData);
                vertexColorTexture.filterMode = FilterMode.Point;
                vertexColorTexture.Apply();
            }

            hasUVAnim = reader.ReadBoolean();
            if (hasUVAnim)
            {
                readTextureWidth = reader.ReadInt32();
                readTextureHeight = reader.ReadInt32();
                byteLength = reader.ReadInt32();
                var uvData = reader.ReadBytes(byteLength);
                uvTexture = new Texture2D(readTextureWidth, readTextureHeight, TextureFormat.RGBAHalf, false);
                uvTexture.LoadRawTextureData(uvData);
                uvTexture.filterMode = FilterMode.Point;
                uvTexture.Apply();
            }
        }

        public Animation FindAnimation(string name)
        {
            if (animations != null)
            {
                foreach (var animation in animations)
                {
                    if (animation.name == name)
                        return animation;
                }
            }
            Debug.LogError($"Can not find animation info with name:{name}");
            return null;
        }

        public int GetBoneCount()
        {
            if (bonesData == null)
            {
                return 0;
            }
            return bonesData.Length;
        }

        public BoneData GetBone(string boneName)
        {
            if (bonesData == null)
            {
                return default;
            }
            for (int i = 0; i < bonesData.Length; i++)
            {
                if (bonesData[i].name == boneName)
                    return bonesData[i];
            }
            return default;
        }

        public Vector3 GetBoneWorldPos(string boneName, int frame)
        {
            var boneTransform = GetBoneLocalTransform(boneName, frame);
            return boneTransform.GetPosition();
        }

        public Matrix4x4 GetBoneLocalTransform(string boneName, int frame, bool flipX = false)
        {
            if (!hasAttackBone || boneName != "attack")
            {
                Debug.LogError($"Only attack bone is available, requested: {boneName}");
                return default;
            }
            return GetAttackBoneLocalTransform(frame, flipX);
        }

        public Matrix4x4 GetBoneLocalTransform(int boneIndex, int frame = 0, bool flipX = false)
        {
            // boneIndex 只可能是 0（attack）
            if (!hasAttackBone)
            {
                return default;
            }
            if (frame == 0)
            {
                return bonesData != null && bonesData.Length > 0 ? bonesData[0].bindPose : default;
            }
            return GetAttackBoneLocalTransform(frame, flipX);
        }

        // 兼容旧 API：原 GetBoneTransform(int boneIndex, int frame)
        public Matrix4x4 GetBoneTransform(int boneIndex, int frame = 0)
        {
            return GetBoneLocalTransform(boneIndex, frame, false);
        }

        Matrix4x4 GetAttackBoneLocalTransform(int frame, bool flipX)
        {
            if (attackBoneMatrices == null || frame < 0 || frame >= attackBoneMatrices.Length)
            {
                return default;
            }
            var result = attackBoneMatrices[frame];
            if (flipX)
            {
                result.m03 = -result.m03;
            }
            return result;
        }

        public float GetBoneLength(int boneIndex)
        {
            if (bonesData == null || boneIndex >= bonesData.Length)
            {
                return 0;
            }
            return bonesData[boneIndex].length;
        }
    }
}

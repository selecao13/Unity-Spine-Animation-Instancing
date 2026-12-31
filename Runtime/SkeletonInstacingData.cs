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
        /// Per-frame matrices of baked bones (row 0 = (A,B,0,WorldX), row 1 = (C,D,0,WorldY)), frame-major layout:
        /// index = frame * bakedBoneCount + boneIndex. frame is the global frame (frameOffset + localFrame).
        /// </summary>
        public Matrix4x4[] boneMatrices { get; private set; }
        public int bakedBoneCount { get; private set; }
        public int totalBoneFrameCount { get; private set; }
        public bool hasAttackBone => FindBoneIndex("attack") >= 0;

        public BoneData[] bonesData { get; private set; }

        private bool m_Disposed;

        public SkeletonInstancingData(SkeletonInstancingDataAsset dataAsset)
        {
            try
            {
                name = dataAsset.name;
                bonesData = dataAsset.bonesData;
                InitAnimationData(dataAsset.animationDataAsset.bytes);
                sharedMaterial = dataAsset.sharedMaterial;
                sharedMesh = dataAsset.sharedMesh;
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

        // Only called by the owning DataAsset when the asset is destroyed; component hiding/pooling is not a release point.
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
            boneMatrices = null;
            bakedBoneCount = 0;
            totalBoneFrameCount = 0;
            bonesData = null;
        }

        private void ClearOwnedTextureBinding(int propertyId, Texture2D texture)
        {
            // A newer generation of data may already be bound to the same imported material; do not clear its textures.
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

            // Baked bone data (optional, multi-select): int boneCount; if > 0: per-bone name + length; int totalFrameCount;
            // then per-frame per-bone 6 floats (a,b,worldX,c,d,worldY) -> reconstructed into a frame-major Matrix4x4 array
            var bakedBoneCountRead = reader.ReadInt32();
            string[] bakedBoneNames = null;
            float[] bakedBoneLengths = null;
            if (bakedBoneCountRead > 0)
            {
                bakedBoneNames = new string[bakedBoneCountRead];
                bakedBoneLengths = new float[bakedBoneCountRead];
                for (int i = 0; i < bakedBoneCountRead; i++)
                {
                    bakedBoneNames[i] = reader.ReadString();
                    bakedBoneLengths[i] = reader.ReadSingle();
                }
                bakedBoneCount = bakedBoneCountRead;

                var totalFrameCount = reader.ReadInt32();
                var maxExpectedFrames = 0;
                for (int i = 0; i < animations.Length; i++)
                {
                    maxExpectedFrames += animations[i].frameCount;
                }
                if (totalFrameCount <= 0 || totalFrameCount > maxExpectedFrames)
                {
                    Debug.LogError($"[SkeletonInstancingData] {name} Invalid totalFrameCount={totalFrameCount}, expected max={maxExpectedFrames}. The asset may need re-baking.");
                    if (totalFrameCount > 0)
                    {
                        var skipBytes = (long)totalFrameCount * bakedBoneCountRead * 24;
                        reader.BaseStream.Seek(skipBytes, SeekOrigin.Current);
                    }
                }
                else
                {
                    totalBoneFrameCount = totalFrameCount;
                    boneMatrices = new Matrix4x4[totalFrameCount * bakedBoneCountRead];
                    for (int f = 0; f < totalFrameCount; f++)
                    {
                        for (int b = 0; b < bakedBoneCountRead; b++)
                        {
                            float a = reader.ReadSingle();
                            float b01 = reader.ReadSingle();
                            float worldX = reader.ReadSingle();
                            float c = reader.ReadSingle();
                            float d = reader.ReadSingle();
                            float worldY = reader.ReadSingle();
                            boneMatrices[f * bakedBoneCountRead + b] = new Matrix4x4(
                                new Vector4(a, c, 0, 0),
                                new Vector4(b01, d, 0, 0),
                                new Vector4(0, 0, 1, 0),
                                new Vector4(worldX, worldY, 0, 1)
                            );
                        }
                    }
                }
            }
            else
            {
                bakedBoneCount = 0;
                totalBoneFrameCount = 0;
                boneMatrices = null;
            }

            // Merge the bone list from the bytes with the asset's bindPose (keep the asset bindPose when orders match and names are equal)
            if (bakedBoneNames != null)
            {
                var parsedBones = new BoneData[bakedBoneNames.Length];
                for (int i = 0; i < parsedBones.Length; i++)
                {
                    Matrix4x4 bindPose = Matrix4x4.identity;
                    if (bonesData != null && i < bonesData.Length && bonesData[i].name == bakedBoneNames[i])
                        bindPose = bonesData[i].bindPose;
                    parsedBones[i] = new BoneData
                    {
                        name = bakedBoneNames[i],
                        index = i,
                        bindPose = bindPose,
                        length = bakedBoneLengths[i],
                    };
                }
                bonesData = parsedBones;
            }
            else
            {
                bonesData = null;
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

        public string GetBoneName(int boneIndex)
        {
            if (bonesData == null || boneIndex < 0 || boneIndex >= bonesData.Length)
            {
                return null;
            }
            return bonesData[boneIndex].name;
        }

        public int FindBoneIndex(string boneName)
        {
            if (bonesData == null || string.IsNullOrEmpty(boneName))
            {
                return -1;
            }
            for (int i = 0; i < bonesData.Length; i++)
            {
                if (bonesData[i].name == boneName)
                    return i;
            }
            return -1;
        }

        public BoneData GetBone(string boneName)
        {
            var index = FindBoneIndex(boneName);
            return index >= 0 ? bonesData[index] : default;
        }

        public Vector3 GetBoneWorldPos(string boneName, int frame)
        {
            var boneTransform = GetBoneLocalTransform(boneName, frame);
            return boneTransform.GetPosition();
        }

        /// <summary>
        /// Returns the local matrix of a baked bone at the given global frame (animation global frame = frameOffset + localFrame).
        /// Logs an error and returns a zero matrix if the bone is not baked; falls back to the baked setup pose (bindPose) when the frame is out of range or no per-frame data exists.
        /// </summary>
        public Matrix4x4 GetBoneLocalTransform(string boneName, int frame, bool flipX = false)
        {
            var boneIndex = FindBoneIndex(boneName);
            if (boneIndex < 0)
            {
                Debug.LogError($"Bone is not baked: {boneName}");
                return default;
            }
            return GetBoneLocalTransform(boneIndex, frame, flipX);
        }

        public Matrix4x4 GetBoneLocalTransform(int boneIndex, int frame = 0, bool flipX = false)
        {
            if (bonesData == null || boneIndex < 0 || boneIndex >= bonesData.Length)
            {
                Debug.LogError($"Invalid baked bone index: {boneIndex}");
                return default;
            }
            Matrix4x4 result;
            if (boneMatrices == null || bakedBoneCount <= 0 || frame < 0 || frame >= totalBoneFrameCount)
            {
                // Fall back to the setup pose when there is no per-frame data (validation failed) or the frame is out of range
                result = bonesData[boneIndex].bindPose;
            }
            else
            {
                result = boneMatrices[frame * bakedBoneCount + boneIndex];
            }
            if (flipX)
            {
                result.m03 = -result.m03;
            }
            return result;
        }

        // Legacy API compatibility: the original GetBoneTransform(int boneIndex, int frame)
        public Matrix4x4 GetBoneTransform(int boneIndex, int frame = 0)
        {
            return GetBoneLocalTransform(boneIndex, frame, false);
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

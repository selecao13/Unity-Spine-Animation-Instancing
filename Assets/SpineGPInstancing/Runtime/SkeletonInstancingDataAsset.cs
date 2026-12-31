using UnityEngine;
using System;
using System.Collections.Generic;
namespace Spine.Instancing
{
    [Serializable]
    public struct BoneData
    {
        public string name;
        public int index;
        public Matrix4x4 bindPose;
        public float length;
    }

    public class SkeletonInstancingDataAsset : ScriptableObject
    {
        [SerializeField]
        public Material sharedMaterial;

        [SerializeField]
        public Mesh sharedMesh;

        [SerializeField]
        public TextAsset animationDataAsset;

        [HideInInspector]
        [SerializeField]
        public BoneData[] bonesData;

        [SerializeField]
        [Range(0f, 1f)]
        public float mixDuration = 0.2f;

        private SkeletonInstancingData m_skeletonGPUAniamtionData;
        // Editor 显式 Reload 可能仍有预览/场景组件使用旧代数据，随资产一起释放。
        private List<SkeletonInstancingData> m_PreviousData;

        public SkeletonInstancingData GetSkeletonInstancingData(bool realod = false)
        {
            if (animationDataAsset == null)
            {
                return null;
            }

            if (m_skeletonGPUAniamtionData != null && !realod)
            {
                return m_skeletonGPUAniamtionData;
            }

            // 先构建成功再替换；失败时保留仍可使用的旧数据。
            var next = new SkeletonInstancingData(this);
            var previous = m_skeletonGPUAniamtionData;
            m_skeletonGPUAniamtionData = next;
            if (previous != null)
            {
                if (m_PreviousData == null)
                    m_PreviousData = new List<SkeletonInstancingData>();
                m_PreviousData.Add(previous);
            }
            return m_skeletonGPUAniamtionData;
        }

        private void OnDisable()
        {
            ReleaseGeneratedData();
        }

        private void OnDestroy()
        {
            ReleaseGeneratedData();
        }

        private void ReleaseGeneratedData()
        {
            var previous = m_skeletonGPUAniamtionData;
            m_skeletonGPUAniamtionData = null;
            previous?.DisposeOwnedResources();
            if (m_PreviousData != null)
            {
                foreach (var data in m_PreviousData)
                    data.DisposeOwnedResources();
                m_PreviousData.Clear();
                m_PreviousData = null;
            }
        }

        public void Clear()
        {
            animationDataAsset = null;
        }
    }
}

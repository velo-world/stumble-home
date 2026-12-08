using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// 런타임 프로토타입용 머티리얼 캐시.
    /// URP가 실제로 활성화돼 있으면 URP/Lit, 아니면 Built-in Standard를 써서
    /// 어느 렌더 파이프라인에서도 분홍색(누락 셰이더) 없이 보이게 한다.
    /// </summary>
    public static class PrototypeMaterials
    {
        private static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();
        private static Shader _litShader;
        private static Shader _glowShader;

        public static Material Get(string key, Color color, float smoothness = 0.15f, float metallic = 0f)
        {
            if (Cache.TryGetValue(key, out Material cached) && cached != null) return cached;

            Material material = new Material(GetLitShader())
            {
                name = "Prototype_" + key
            };

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);

            Cache[key] = material;
            return material;
        }

        public static Material GetEmissive(string key, Color color, float intensity = 2f)
        {
            if (Cache.TryGetValue(key, out Material cached) && cached != null) return cached;

            Material material = new Material(GetLitShader())
            {
                name = "Prototype_" + key
            };

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * intensity);
            }

            Cache[key] = material;
            return material;
        }

        /// <summary>
        /// 빛줄기·바닥 조명처럼 겹쳐 그리는 반투명 발광용 셰이더.
        /// 버텍스 색을 그대로 쓰므로 메시 정점 알파로 거리 페이드를 줄 수 있다.
        /// </summary>
        public static Shader GetGlowShader()
        {
            if (_glowShader != null) return _glowShader;

            string[] candidates = { "Sprites/Default", "Legacy Shaders/Particles/Additive", "Unlit/Transparent" };
            foreach (string shaderName in candidates)
            {
                _glowShader = Shader.Find(shaderName);
                if (_glowShader != null) break;
            }

            if (_glowShader == null) _glowShader = GetLitShader();
            return _glowShader;
        }

        private static Shader GetLitShader()
        {
            if (_litShader != null) return _litShader;

            bool urpActive = GraphicsSettings.currentRenderPipeline != null;
            string[] candidates = urpActive
                ? new[] { "Universal Render Pipeline/Lit", "Standard", "Sprites/Default" }
                : new[] { "Standard", "Universal Render Pipeline/Lit", "Sprites/Default" };

            foreach (string shaderName in candidates)
            {
                _litShader = Shader.Find(shaderName);
                if (_litShader != null) break;
            }

            return _litShader;
        }
    }
}

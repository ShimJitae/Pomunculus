// 포션으로 생긴 오브젝트(장판, 장애물 등)를 정해진 시간 뒤 바로 지우지 않고 서서히 사라지게 한다
// 파티클은 새로 내보내기만 멈춰 남은 입자가 수명대로 사라지고, 선은 투명해지고, 메쉬는 작아진다
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class PotionFadeOut : MonoBehaviour
{
    [Tooltip("선이 투명해지고 메쉬가 작아지는 데 걸리는 시간")]
    [SerializeField] private float fadeDuration = 0.5f;
    [Tooltip("남은 파티클이 사라지기를 기다리는 최대 시간. 수명이 더 긴 입자는 이 시간 안에 사라지도록 남은 수명을 줄인다")]
    [SerializeField] private float maxParticleWait = 1.5f;

    private Coroutine fadeRoutine;

    public bool IsFading { get; private set; }

    // 사라지기 시작할 때 한 번 알린다 (장판은 이때 효과 주기를 멈춘다)
    public event Action OnFadeStarted;

    // target을 delay초 뒤에 서서히 사라지게 한다. 이미 붙어 있으면 시간만 새로 정한다
    public static PotionFadeOut Schedule(GameObject target, float delay)
    {
        if (!target.TryGetComponent(out PotionFadeOut fadeOut))
            fadeOut = target.AddComponent<PotionFadeOut>();
        fadeOut.Begin(delay);
        return fadeOut;
    }

    // delay초 뒤에 사라지기 시작한다
    public void Begin(float delay)
    {
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        fadeRoutine = StartCoroutine(FadeRoutine(Mathf.Max(0f, delay)));
    }

    private IEnumerator FadeRoutine(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);

        IsFading = true;
        OnFadeStarted?.Invoke();
        DisableBlocking();
        float particleWait = StopParticles();

        var lines = GetComponentsInChildren<LineRenderer>(true);
        var lineGradients = new Gradient[lines.Length];
        for (int i = 0; i < lines.Length; i++) lineGradients[i] = lines[i].colorGradient;

        var meshRenderers = GetComponentsInChildren<MeshRenderer>(true);
        var meshes = new List<Transform>();
        var meshScales = new List<Vector3>();
        foreach (MeshRenderer meshRenderer in meshRenderers)
        {
            meshes.Add(meshRenderer.transform);
            meshScales.Add(meshRenderer.transform.localScale);
        }

        float elapsed = 0f;
        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            float remaining = 1f - Mathf.Clamp01(elapsed / fadeDuration);
            for (int i = 0; i < lines.Length; i++)
                if (lines[i] != null) lines[i].colorGradient = MultiplyAlpha(lineGradients[i], remaining);
            for (int i = 0; i < meshes.Count; i++)
                if (meshes[i] != null) meshes[i].localScale = meshScales[i] * remaining;
            yield return null;
        }

        foreach (LineRenderer line in lines) if (line != null) line.enabled = false;
        foreach (MeshRenderer meshRenderer in meshRenderers) if (meshRenderer != null) meshRenderer.enabled = false;

        float waitForParticles = Mathf.Min(particleWait, maxParticleWait) - fadeDuration;
        if (waitForParticles > 0f) yield return new WaitForSeconds(waitForParticles);
        Destroy(gameObject);
    }

    // 사라지는 동안 길을 막거나 부딪히지 않도록 충돌체와 길막을 먼저 끈다
    private void DisableBlocking()
    {
        foreach (Collider blockingCollider in GetComponentsInChildren<Collider>(true)) blockingCollider.enabled = false;
        foreach (NavMeshObstacle obstacle in GetComponentsInChildren<NavMeshObstacle>(true)) obstacle.enabled = false;
    }

    // 새 입자 방출을 멈추고, 수명이 긴 입자는 maxParticleWait 안에 사라지도록 남은 수명을 줄인다.
    // 남은 입자가 다 사라지는 데 걸리는 시간을 돌려준다
    private float StopParticles()
    {
        float longest = 0f;
        foreach (ParticleSystem system in GetComponentsInChildren<ParticleSystem>(true))
        {
            system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            int count = system.particleCount;
            if (count == 0) continue;

            var particles = new ParticleSystem.Particle[count];
            count = system.GetParticles(particles);
            for (int i = 0; i < count; i++)
            {
                particles[i].remainingLifetime = Mathf.Min(particles[i].remainingLifetime, maxParticleWait);
                longest = Mathf.Max(longest, particles[i].remainingLifetime);
            }
            system.SetParticles(particles, count);
        }
        return longest;
    }

    private static Gradient MultiplyAlpha(Gradient source, float multiplier)
    {
        var alphaKeys = source.alphaKeys;
        for (int i = 0; i < alphaKeys.Length; i++) alphaKeys[i].alpha *= multiplier;
        var result = new Gradient { mode = source.mode };
        result.SetKeys(source.colorKeys, alphaKeys);
        return result;
    }
}

using System.Collections;
using UnityEngine;

/// <summary>
/// Owns an entity's sprite colour: the base colour (alive, dead) and short hit flashes on
/// top of it. A strong hit also shakes the object. One flash at a time: a new flash
/// replaces the running one, and the colour always returns to the base colour, never to
/// the colour of an interrupted flash.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class SpriteFlash : MonoBehaviour
{
    [SerializeField] private float shakeIntensity = 0.1f;

    private SpriteRenderer spriteRenderer;
    private Color baseColor;
    private Coroutine running;
    private bool shaking;
    private Vector3 shakeOrigin;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        baseColor = spriteRenderer.color;
    }

    private void OnDisable() => Stop();

    /// <summary>Sets the colour the sprite shows between flashes, cancelling any flash.</summary>
    public void SetBaseColor(Color color)
    {
        Stop();
        baseColor = color;
        spriteRenderer.color = color;
    }

    public void Flash(Color color, float duration)
    {
        Stop();
        running = StartCoroutine(FlashRoutine(color, duration, shake: false));
    }

    public void FlashAndShake(Color color, float duration)
    {
        Stop();
        running = StartCoroutine(FlashRoutine(color, duration, shake: true));
    }

    private IEnumerator FlashRoutine(Color color, float duration, bool shake)
    {
        spriteRenderer.color = color;
        if (shake)
        {
            shaking = true;
            shakeOrigin = transform.position;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (shake)
            {
                transform.position = shakeOrigin + new Vector3(
                    Random.Range(-shakeIntensity, shakeIntensity),
                    Random.Range(-shakeIntensity, shakeIntensity),
                    0f);
            }
            elapsed += Time.deltaTime;
            yield return null;
        }

        running = null;
        Restore();
    }

    private void Stop()
    {
        if (running == null) return;
        StopCoroutine(running);
        running = null;
        Restore();
    }

    private void Restore()
    {
        spriteRenderer.color = baseColor;
        if (!shaking) return;
        transform.position = shakeOrigin;
        shaking = false;
    }
}

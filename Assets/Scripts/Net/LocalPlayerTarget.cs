using System;
using UnityEngine;

/// <summary>
/// Người chơi góc nhìn thứ nhất của máy này, nhìn từ phía quái. Tự gắn lên Player (MonsterBase / NetWorld gọi For()).
/// </summary>
public class LocalPlayerTarget : PlayerTarget
{
    private PlayerHealth health;
    private PlayerHiding hiding;
    private BloodTrail blood;
    private Flashlight flashlight;
    private SanitySystem sanity;
    private PlayerRestraint restraint;
    private Camera cam;

    public PlayerHealth Health => health;

    public static LocalPlayerTarget For(Transform player)
    {
        if (player == null) return null;
        if (!player.TryGetComponent(out LocalPlayerTarget t)) t = player.gameObject.AddComponent<LocalPlayerTarget>();
        return t;
    }

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        hiding = GetComponent<PlayerHiding>();
        blood = GetComponent<BloodTrail>();
        flashlight = GetComponentInChildren<Flashlight>(true);
        sanity = GetComponent<SanitySystem>();
        PlayerLook look = GetComponent<PlayerLook>();
        cam = look != null ? look.cam : Camera.main;
    }

    public override bool IsLocal => true;
    public override ulong ClientId => Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening
        ? Unity.Netcode.NetworkManager.Singleton.LocalClientId : 0UL;
    public override bool IsAlive => health != null && !health.IsDead;
    public override bool IsHidden => hiding != null && hiding.IsHidden;
    public override HidingSpot Spot => hiding != null ? hiding.Spot : null;
    public override bool IsBleeding => blood != null && blood.IsBleeding;
    public override Vector3 EyePosition => cam != null ? cam.transform.position : transform.position + Vector3.up * 0.8f;
    public override Vector3 ViewForward => cam != null ? cam.transform.forward : transform.forward;
    public override float Sanity01 => sanity != null ? sanity.Normalized : 1f;
    private PlayerMotor motorRef;
    public override bool IsCrouching => (motorRef != null || TryGetComponent(out motorRef)) && motorRef.IsCrouching;

    public override void Damage(float amount, string cause, MonsterBase killer)
    {
        if (!IsAlive) return;
        GameSession.LastDeathCause = cause;
        MonsterBase.LastKiller = killer;
        health.Damage(amount);
        if (IsAlive) { MonsterBase.LastKiller = null; GameSession.LastDeathCause = null; } // chưa chết: không giữ lại
    }

    public override void Kill(string cause, MonsterBase killer)
    {
        if (!IsAlive) return;
        GameSession.LastDeathCause = cause;
        MonsterBase.LastKiller = killer;
        health.Damage(health.Max * 10f);
    }

    public override bool Restrain(string message, float time, int presses, float dps, Action onEscaped, Action onFailed)
    {
        if (restraint == null && !TryGetComponent(out restraint)) restraint = gameObject.AddComponent<PlayerRestraint>();
        return restraint.Restrain(message, time, presses, dps, onEscaped, onFailed);
    }

    public override void FreeFromRestraint()
    {
        if (restraint != null || TryGetComponent(out restraint)) restraint.Rescue();
    }

    public override bool IsIlluminating(Vector3 point, LayerMask occluders) =>
        flashlight != null && flashlight.IsIlluminating(point, occluders);

    public override void DrainFlashlight(float amount)
    {
        if (flashlight != null) flashlight.Drain(amount);
    }

    public override void DamageSanity(float amount)
    {
        if (sanity != null) sanity.Damage(amount);
    }

    public override void Stun(float duration)
    {
        if (!IsAlive) return;
        if (!TryGetComponent(out PlayerStun s)) s = gameObject.AddComponent<PlayerStun>();
        s.Stun(duration);
    }

    public override void Toast(string message, float duration = 3f)
    {
        if (ScreenOverlay.Instance != null) ScreenOverlay.Instance.Toast(message, duration);
    }
}

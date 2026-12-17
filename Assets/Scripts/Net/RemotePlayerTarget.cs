using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

/// <summary>
/// (Chỉ ở HOST) capsule của một client, nhìn từ phía quái: đọc trạng thái từ NetworkVariable của NetPlayerAvatar,
/// mọi tác động (sát thương, đè, hút pin, giảm sanity, thông báo) gửi RPC về máy của người đó.
/// NetPlayerAvatar tự gắn component này khi spawn trên host.
/// </summary>
[RequireComponent(typeof(NetPlayerAvatar))]
public class RemotePlayerTarget : PlayerTarget
{
    // Chùm đèn pin giống Flashlight mặc định (range 16 m, góc 60°)
    private const float FlashRange = 16f;
    private const float FlashHalfAngle = 30f;

    private NetPlayerAvatar avatar;
    private int nextToken;
    private readonly Dictionary<int, (Action escaped, Action failed)> restraints = new Dictionary<int, (Action, Action)>();

    private void Awake() => avatar = GetComponent<NetPlayerAvatar>();

    public override bool IsLocal => false;
    public override ulong ClientId => avatar.OwnerClientId;
    public override bool IsAlive => avatar.IsSpawned && !avatar.IsDead;
    public override bool IsHidden => avatar.IsHidden;
    public override HidingSpot Spot => avatar.HideSpotId >= 0 ? WorldRegistry.Get<HidingSpot>(WorldRegistry.Kind.Hide, avatar.HideSpotId) : null;
    public override bool IsBleeding => avatar.IsBleeding;
    public override Vector3 EyePosition => avatar.EyePosition;
    public override Vector3 ViewForward => avatar.ViewForward;
    public override float Sanity01 => avatar.Sanity01;
    public override bool IsCrouching => avatar.IsCrouching;

    public override void Damage(float amount, string cause, MonsterBase killer)
    {
        if (!IsAlive) return; // phòng an toàn không còn chặn quái (quái tự quyết qua PlayerSafe)
        avatar.DamageRpc(amount, new FixedString128Bytes(Clip(cause)), false);
    }

    public override void Kill(string cause, MonsterBase killer)
    {
        if (!IsAlive) return; // phòng an toàn không còn chặn quái (quái tự quyết qua PlayerSafe)
        avatar.DamageRpc(0f, new FixedString128Bytes(Clip(cause)), true);
    }

    public override bool Restrain(string message, float time, int presses, float dps, Action onEscaped, Action onFailed)
    {
        if (!IsAlive) return false;
        int token = ++nextToken;
        restraints[token] = (onEscaped, onFailed);
        avatar.RestrainRpc(new FixedString128Bytes(Clip(message)), time, presses, dps, token);
        return true;
    }

    public override void FreeFromRestraint() => avatar.RescueRpc();

    public void OnRestrainResult(int token, bool escaped)
    {
        if (!restraints.TryGetValue(token, out var cb)) return;
        restraints.Remove(token);
        if (escaped) cb.escaped?.Invoke();
        else cb.failed?.Invoke();
    }

    public override bool IsIlluminating(Vector3 point, LayerMask occluders)
    {
        if (!avatar.FlashOn || !IsAlive || IsHidden) return false;
        Vector3 from = EyePosition;
        Vector3 to = point - from;
        float dist = to.magnitude;
        if (dist > FlashRange || dist < 0.01f) return false;
        if (Vector3.Angle(ViewForward, to) > FlashHalfAngle) return false;
        return !Physics.Raycast(from, to / dist, dist - 0.1f, occluders, QueryTriggerInteraction.Ignore);
    }

    public override void DrainFlashlight(float amount) => avatar.DrainFlashlightRpc(amount);
    public override void DamageSanity(float amount) => avatar.SanityRpc(amount);
    public override void Stun(float duration) => avatar.StunRpc(duration);
    public override void Toast(string message, float duration = 3f) =>
        avatar.ToastRpc(new FixedString128Bytes(Clip(message)), duration);

    private static string Clip(string s) => string.IsNullOrEmpty(s) ? "" : s.Length > 120 ? s.Substring(0, 120) : s;
}

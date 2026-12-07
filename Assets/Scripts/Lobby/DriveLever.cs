using System.Collections;
using UnityEngine;

/// <summary>Cần gạt đỏ trong xe tải: kéo để lái tới căn nhà của hợp đồng đang chọn (online: chỉ host).</summary>
public class DriveLever : Interactable
{
    [SerializeField] private Transform handle;
    [SerializeField] private Vector3 pulledEuler = new Vector3(-55f, 0f, 0f);

    private bool pulled;

    public override string OnLook()
    {
        LobbyDirector d = LobbyDirector.Instance;
        if (d == null) return "";
        if (NetWorld.IsClient) return "Only the host can drive the truck";
        return pulled ? "" : $"[E] Pull the lever - drive to {d.Current.House}";
    }

    protected override void Interact()
    {
        LobbyDirector d = LobbyDirector.Instance;
        if (d == null || pulled) return;
        if (!d.CanDrive) { d.Drive(); return; } // client: báo chỉ host được lái
        pulled = true;
        StartCoroutine(PullThenDrive(d));
    }

    private IEnumerator PullThenDrive(LobbyDirector d)
    {
        PlayerSfx.Play(PlayerSfx.FuseLever, transform.position, 0.9f, 12f);
        Quaternion from = handle != null ? handle.localRotation : Quaternion.identity;
        Quaternion to = from * Quaternion.Euler(pulledEuler);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
        {
            if (handle != null) handle.localRotation = Quaternion.Slerp(from, to, t);
            yield return null;
        }
        AudioLibrary.PlayAt("Lobby/Engine", transform.position, 1f, 20f, () => ProceduralAudio.Growl(0.45f), 0.02f, 0f);
        yield return new WaitForSeconds(0.6f);
        d.Drive();
    }
}

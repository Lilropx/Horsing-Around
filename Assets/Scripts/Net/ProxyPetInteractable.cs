/// <summary>(Client, online) Vuốt mèo của host: nhìn vào bóng mèo, bấm [E] -> RPC lên host (mèo thật ở host).</summary>
public class ProxyPetInteractable : Interactable
{
    public NetMonsterProxy proxy;

    public override string OnLook() => proxy != null ? proxy.PetPrompt : string.Empty;

    protected override void Interact()
    {
        if (proxy != null && proxy.IsSpawned) proxy.PetRpc();
    }
}

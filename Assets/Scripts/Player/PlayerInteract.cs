using System.Collections;
using UnityEngine;

/// <summary>
/// Tương tác (E), nhặt/cầm/thả/ném đồ và đặt tấm tường vào WallSlot.
/// Đồ nhặt được vào túi PlayerInventory (3 ô): đồ ở ô đang chọn được cầm trên tay,
/// đồ ở ô khác bị ẩn. Phím 1/2/3 hoặc lăn chuột để đổi ô.
/// </summary>
[RequireComponent(typeof(PlayerLook), typeof(PlayerUI), typeof(InputManager))]
public class PlayerInteract : MonoBehaviour
{
    [Header("Interaction")]
    [SerializeField] private float distance = 3f;
    [SerializeField] private LayerMask mask;

    [Header("Hold / Throw")]
    [SerializeField] private Transform holdArea;
    [Tooltip("Vị trí HoldArea so với camera (gần tay, để đồ cầm luôn trọn trong tầm nhìn và không thò ra sau tường)")]
    [SerializeField] private Vector3 holdLocalPosition = new Vector3(0.4f, -0.38f, 0.9f);
    [SerializeField] private float throwForce = 10f; // m/s (VelocityChange, không phụ thuộc khối lượng)
    [SerializeField] private float collisionRestoreDelay = 0.25f;

    [Header("Placement (WallSlot)")]
    [Tooltip("Layer của collider/trigger trên WallSlot. Để trống = tắt tính năng đặt")]
    [SerializeField] private LayerMask placeMask;

    private const string HintUse = "G - Drop\nLeft Click - Use";
    private const string HintThrow = "G - Drop\nLeft Click - Throw";
    private const string HintPlace = "G - Drop\nLeft Click - Place";
    private const string PromptFull = "Inventory full";

    private Camera cam;
    private PlayerUI playerUI;
    private InputManager inputManager;
    private PlayerInventory inventory;
    private CharacterController controller;
    private int heldItemLayer;

    // Cache raycast tương tác
    private Interactable currentTarget;
    private Collider lastCollider;
    private Interactable lastInteractable;

    // Cache raycast đặt tường
    private Collider lastSlotCollider;
    private WallSlot lastSlot;
    private WallSlot previewSlot;

    /// <summary>Ô đang cầm trên tay (có thể trống).</summary>
    private PlayerInventory.Slot Held => inventory.Active;

    /// <summary>Vật đang cầm (null nếu tay trống). Repairable dùng để kiểm tra vật liệu.</summary>
    public GameObject HeldObject => Held.IsEmpty ? null : Held.obj;

    /// <summary>Vật đang nhắm tới (null nếu không có). CrosshairUI dùng để đổi icon.</summary>
    public Interactable CurrentTarget => currentTarget;

    public PlayerInventory Inventory => inventory;

    private void Awake()
    {
        cam = GetComponent<PlayerLook>().cam;
        playerUI = GetComponent<PlayerUI>();
        inputManager = GetComponent<InputManager>();
        controller = GetComponentInParent<CharacterController>();
        heldItemLayer = LayerMask.NameToLayer("HeldItem");
        if (holdArea != null && holdArea.parent == cam.transform)
        {
            holdArea.localPosition = holdLocalPosition;
            if (holdArea.TryGetComponent(out ItemSway sway)) sway.Rebase(); // sway quanh vị trí mới
        }

        // Scene cũ chưa có PlayerInventory thì tự thêm
        if (!TryGetComponent(out inventory)) inventory = gameObject.AddComponent<PlayerInventory>();
    }

    private void Update()
    {
        HandleSlotSwitch();

        if (!Held.IsEmpty)
        {
            if (HandleHeld()) return; // đã dùng hết input của frame này
        }
        else
        {
            // Vật trong tay bị Destroy từ bên ngoài -> dọn ô để HUD cập nhật
            if (!ReferenceEquals(Held.obj, null)) ClearDestroyed();
            playerUI.UpdatePlayerHint(string.Empty);
            SetPreviewSlot(null);
        }

        HandleInteraction();
    }

    // Cập nhật vị trí sau khi camera đã xoay xong -> không bị trễ / rung
    private void LateUpdate()
    {
        if (!Held.IsEmpty)
            PlaceInHand(Held);
    }

    // ==================================================
    // ĐỔI Ô
    // ==================================================

    private void HandleSlotSwitch()
    {
        int key = inputManager.SlotKeyPressed(); // -1 = không bấm
        if (key >= 0 && key < inventory.Count)
        {
            SelectSlot(key);
            return;
        }

        int step = inputManager.ScrollStep();
        if (step != 0) SelectSlot(inventory.ActiveIndex + step);
    }

    /// <summary>Chọn ô (vòng lại nếu vượt). Cất đồ đang cầm, lấy đồ ở ô mới ra.</summary>
    public void SelectSlot(int index)
    {
        index = (index % inventory.Count + inventory.Count) % inventory.Count;
        if (index == inventory.ActiveIndex) return;

        Stash(Held);
        inventory.SetActiveIndex(index);
        Draw(Held);
        if (!Held.IsEmpty) NetSfx.Player(PlayerSfx.SwitchSlot, transform.position + Vector3.up * 0.4f, 0.4f, 6f, 0.05f);
    }

    private void Stash(PlayerInventory.Slot s)
    {
        SetPreviewSlot(null);
        if (s.IsEmpty) return;

        if (s.usable != null) s.usable.Unequip();
        s.obj.SetActive(false);
    }

    private void Draw(PlayerInventory.Slot s)
    {
        if (s.IsEmpty) return;

        PlaceInHand(s);
        s.obj.SetActive(true);
        if (s.usable != null) s.usable.Equip(cam.transform);
    }

    private void ClearDestroyed()
    {
        Held.Clear();
        inventory.NotifyChanged();
    }

    // ==================================================
    // ĐANG CẦM ITEM
    // ==================================================

    /// <returns>true nếu frame này đã xử lý xong, không cần raycast tương tác nữa</returns>
    private bool HandleHeld()
    {
        WallSlot slot = FindSlot();
        SetPreviewSlot(slot);

        playerUI.UpdatePlayerHint(
            DoorDragger.Blocking ? "G - Drop" :
            slot != null ? HintPlace :
            slotBlockedReason != null ? slotBlockedReason :
            Held.usable != null ? (Held.usable.UseHint ?? HintUse) : HintThrow);

        if (inputManager.DropPressed())
        {
            Release(false);
            return true;
        }

        if (inputManager.UsePressed() && !DoorDragger.Blocking) // nhìn vào cửa: chuột trái để kéo cửa
        {
            if (slot != null)
            {
                // Online: host duyệt rồi mọi máy cùng lắp (tấm đang cầm được gỡ khỏi tay khi sự kiện về)
                if (NetWorld.Active) NetWorld.RequestPlace(slot, Held.item);
                else slot.Place(Detach(true));
            }
            else if (Held.usable != null)
            {
                Held.usable.Use();
            }
            else
            {
                Release(true);
            }
            return true;
        }

        if (Held.usable != null && inputManager.UseHeld() && !DoorDragger.Blocking)
        {
            Held.usable.UseHeld();
        }

        return false;
    }

    private string slotBlockedReason;

    private WallSlot FindSlot()
    {
        slotBlockedReason = null;
        if (placeMask.value == 0) return null;

        Transform c = cam.transform;
        // Không đặt tấm tường xuyên qua tường: tường / đồ rắn trước lỗ thì chặn
        if (!InteractRay.Cast(c.position, c.forward, distance, placeMask, transform, out RaycastHit hit, false))
            return null;

        if (hit.collider != lastSlotCollider)
        {
            lastSlotCollider = hit.collider;
            lastSlot = hit.collider.GetComponentInParent<WallSlot>();
        }

        WallSlot slot = lastSlot;
        if (slot == null) return null;
        if (slot.CanAccept(Held.item)) return slot;
        slotBlockedReason = slot.BlockReason(Held.item);
        return null;
    }

    private void SetPreviewSlot(WallSlot slot)
    {
        if (slot == previewSlot) return;

        if (previewSlot != null) previewSlot.ShowPreview(false);
        previewSlot = slot;
        if (previewSlot != null) previewSlot.ShowPreview(true);
    }

    // ==================================================
    // RAYCAST INTERACTION
    // ==================================================

    private void HandleInteraction()
    {
        Transform c = cam.transform;

        if (InteractRay.Cast(c.position, c.forward, distance, mask, transform, out RaycastHit hit)) // không xuyên tường
        {
            // Chỉ tra lại component khi collider thay đổi
            if (hit.collider != lastCollider)
            {
                lastCollider = hit.collider;
                lastInteractable = hit.collider.GetComponentInParent<Interactable>();
            }

            Interactable interactable = lastInteractable;
            PickableItem pickable = interactable as PickableItem;

            if (interactable != null)
            {
                // Túi đầy thì không nhặt thêm được, chỉ báo cho người chơi biết
                if (pickable != null && inventory.IsFull)
                {
                    ClearTarget();
                    playerUI.UpdateInteractionPrompt(PromptFull);
                    return;
                }

                playerUI.UpdateInteractionPrompt(interactable.OnLook());
                SetTarget(interactable);

                if (inputManager.InteractPressed())
                {
                    if (pickable != null)
                    {
                        PlayerAnimEvents.Fire(AvatarAction.Pickup);
                        PickUp(pickable);
                    }
                    else
                    {
                        PlayerAnimEvents.Fire(AvatarAction.Interact);
                        interactable.BaseInteract(); // Door / Switch / Keypad / Repairable...
                    }
                }
                return;
            }
        }

        ClearTarget();
        playerUI.UpdateInteractionPrompt(string.Empty);
    }

    // ==================================================
    // PICK UP / RELEASE
    // ==================================================

    private void PickUp(PickableItem item)
    {
        // Online: xin host trước (2 người không cầm cùng 1 món); được duyệt thì GrantPickup
        if (NetWorld.Active) { NetWorld.RequestPickup(item); ClearTarget(); return; }
        PickUpLocal(item);
    }

    /// <summary>Host đã cho phép nhặt (online).</summary>
    public bool GrantPickup(PickableItem item)
    {
        if (item == null || inventory.IsFull) return false;
        PickUpLocal(item);
        return true;
    }

    /// <summary>Gỡ một món khỏi túi (vd. máy khác đã dùng nó để lắp cửa sổ). Trả về món đó (đã tách khỏi tay).</summary>
    public GameObject RemoveFromInventory(GameObject obj)
    {
        if (obj == null) return null;
        for (int i = 0; i < inventory.Count; i++)
        {
            PlayerInventory.Slot s = inventory[i];
            if (s.obj != obj) continue;
            if (i == inventory.ActiveIndex) return Detach(true);
            if (s.usable != null) s.usable.Unequip();
            obj.SetLayerRecursive(s.originalLayer);
            SetIgnorePlayer(s.colliders, false);
            obj.SetActive(true);
            s.Clear();
            inventory.NotifyChanged();
            return obj;
        }
        return null;
    }

    private void PickUpLocal(PickableItem item)
    {
        if (!item.TryGetComponent(out Rigidbody rb)) return;

        int index = inventory.FindFreeSlot();
        if (index < 0) return;

        // Nhặt vào ô khác ô đang chọn -> cất đồ đang cầm, chuyển sang ô đó
        if (index != inventory.ActiveIndex)
        {
            Stash(Held);
            inventory.SetActiveIndex(index);
        }

        PlayerInventory.Slot s = Held;
        s.obj = item.gameObject;
        s.rb = rb;
        s.item = item;
        s.obj.TryGetComponent(out s.usable);
        s.colliders = s.obj.GetComponentsInChildren<Collider>();
        s.originalLayer = s.obj.layer;

        // Reset vận tốc TRƯỚC khi bật kinematic (gán velocity cho body kinematic sẽ báo warning;
        // online ở client đồ vốn đã kinematic vì host mô phỏng)
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        rb.useGravity = false;
        rb.isKinematic = true;

        SetIgnorePlayer(s.colliders, true);

        if (heldItemLayer != -1)
            s.obj.SetLayerRecursive(heldItemLayer);

        if (s.usable != null) s.usable.Equip(cam.transform); // dụng cụ ngắm theo camera
        NetSfx.Player(PlayerSfx.Pickup, item.transform.position, 0.55f, 8f);

        ClearTarget();
        playerUI.UpdateInteractionPrompt(string.Empty);
        inventory.NotifyChanged();
    }

    /// <summary>Buông vật khỏi tay mà không đổi trạng thái vật lý. Dùng khi đặt vào WallSlot.</summary>
    public GameObject DetachHeld() => Detach(true);

    /// <summary>Huỷ vật đang cầm (dùng cho vật liệu tiêu hao như Repairable).</summary>
    public void ConsumeHeld()
    {
        GameObject obj = Detach(true);
        if (obj != null) Destroy(obj);
    }

    private GameObject Detach(bool restoreCollisionNow)
    {
        PlayerInventory.Slot s = Held;
        if (s.IsEmpty) return null;

        GameObject obj = s.obj;
        obj.SetLayerRecursive(s.originalLayer); // trả lại layer gốc thay vì hard-code "Interactable"

        if (s.usable != null) s.usable.Unequip();

        if (restoreCollisionNow)
            SetIgnorePlayer(s.colliders, false);
        else
            StartCoroutine(RestoreCollisionAfter(obj, s.colliders, collisionRestoreDelay));

        s.Clear();
        inventory.NotifyChanged();

        SetPreviewSlot(null);
        playerUI.UpdatePlayerHint(string.Empty);
        return obj;
    }

    /// <summary>Đặt đồ vào tay theo tư thế riêng của món đó (PickableItem.holdOffset / holdEuler).</summary>
    private void PlaceInHand(PlayerInventory.Slot s)
    {
        if (s == null || s.IsEmpty) return;
        Vector3 offset = s.item != null ? s.item.holdOffset : Vector3.zero;
        Vector3 euler = s.item != null ? s.item.holdEuler : Vector3.zero;
        s.obj.transform.SetPositionAndRotation(holdArea.TransformPoint(offset), holdArea.rotation * Quaternion.Euler(euler));
    }

    /// <summary>
    /// Kéo vật vừa thả / ném về phía camera nếu có tường giữa mắt và tay,
    /// để không bao giờ thả đồ xuyên qua / ra sau tường.
    /// </summary>
    private void PullOutOfWalls(GameObject obj)
    {
        Vector3 eye = cam.transform.position;
        Vector3 to = obj.transform.position - eye;
        float dist = to.magnitude;
        if (dist < 0.01f) return;
        int mask = ~(1 << obj.layer) & ~LayerMask.GetMask("Player", "HeldItem", "Debris");
        if (Physics.SphereCast(eye, 0.12f, to / dist, out RaycastHit hit, dist, mask, QueryTriggerInteraction.Ignore))
            obj.transform.position = eye + to / dist * Mathf.Max(0.05f, hit.distance - 0.15f);
    }

    private static readonly Collider[] OverlapBuffer = new Collider[16];

    /// <summary>
    /// Thả đồ: dựng thẳng (trục lên = trục lên thế giới, quay theo hướng nhìn) rồi đẩy ra khỏi mọi vật cản
    /// trước khi bật vật lý. Đồ dài (cây lau, búa tạ) đang nghiêng theo tư thế cầm mà thả thẳng ra thì cán
    /// cắm vào tường -> vật lý đẩy văng xuyên ra ngoài nhà.
    /// </summary>
    private void PrepareDrop(GameObject obj, Collider[] cols)
    {
        Vector3 flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) flat = transform.forward;
        obj.transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
        Physics.SyncTransforms();

        int mask = ~LayerMask.GetMask("Player", "HeldItem", "Debris", "Ignore Raycast");
        for (int iter = 0; iter < 4; iter++)
        {
            bool moved = false;
            foreach (Collider c in cols)
            {
                if (c == null || c.isTrigger) continue;
                Bounds b = c.bounds;
                int n = Physics.OverlapBoxNonAlloc(b.center, b.extents, OverlapBuffer, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    Collider other = OverlapBuffer[i];
                    if (other == null || other.transform.IsChildOf(obj.transform)) continue;
                    if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation,
                            other, other.transform.position, other.transform.rotation, out Vector3 dir, out float dist))
                    {
                        obj.transform.position += dir * (dist + 0.01f);
                        moved = true;
                    }
                }
            }
            if (!moved) break;
            Physics.SyncTransforms();
        }
    }

    /// <summary>Chết: thả rơi mọi món trong túi ngay chỗ đứng (không biến mất theo người). Online: đồng bộ như thả tay.</summary>
    public void DropAll()
    {
        if (inventory == null) return;
        for (int i = 0; i < inventory.Count; i++)
        {
            if (inventory[i].IsEmpty) continue;
            if (i != inventory.ActiveIndex)
            {
                Stash(Held);
                inventory.SetActiveIndex(i);
                Draw(Held);
            }
            if (Held.IsEmpty) continue;
            Rigidbody rb = Held.rb;
            Release(false);
            if (rb != null) rb.linearVelocity = new Vector3(Random.Range(-1f, 1f), 0.8f, Random.Range(-1f, 1f)); // tản ra, không chồng lên nhau
        }
        ClearTarget();
    }

    // Drop và Throw gộp làm một
    private void Release(bool throwIt)
    {
        Rigidbody rb = Held.rb;
        GameObject obj = Detach(false);
        if (obj == null) return;
        PlayerAnimEvents.Fire(throwIt ? AvatarAction.Throw : AvatarAction.Interact);

        PullOutOfWalls(obj);
        PrepareDrop(obj, obj.GetComponentsInChildren<Collider>());
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        rb.angularVelocity = Random.insideUnitSphere * 1.5f; // không rơi thẳng đứng cân bằng
        Vector3 throwVel = throwIt ? cam.transform.forward * throwForce : Vector3.zero;
        NetSfx.Player(throwIt ? PlayerSfx.Throw : PlayerSfx.Drop, obj.transform.position, throwIt ? 0.6f : 0.5f, 10f);
        if (throwIt)
            rb.AddForce(throwVel, ForceMode.VelocityChange);

        if (obj.TryGetComponent(out StunThrowable stun)) stun.MarkThrown(NetWorld.LocalClientId); // không tự choáng mình

        // Online: báo host tư thế + vận tốc lúc thả (host mô phỏng vật lý đồ nằm tự do)
        NetWorld.OnLocalRelease(obj, rb, throwVel);
        DefenseNet.OnReleased(obj, throwIt); // flashbang / nước thánh: kích ngòi (sau khi host biết món đồ đã bay)
    }

    private void SetIgnorePlayer(Collider[] cols, bool ignore)
    {
        if (cols == null || controller == null) return;

        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null)
                Physics.IgnoreCollision(cols[i], controller, ignore);
        }
    }

    // Bật lại va chạm với Player sau một lúc để vật vừa thả/ném không tự húc vào người chơi
    private IEnumerator RestoreCollisionAfter(GameObject obj, Collider[] cols, float delay)
    {
        yield return new WaitForSeconds(delay);

        // Vật đã được nhặt lại vào túi trong lúc chờ thì giữ nguyên trạng thái bỏ qua va chạm
        if (IsInInventory(obj)) yield break;

        SetIgnorePlayer(cols, false);
    }

    private bool IsInInventory(GameObject obj)
    {
        if (obj == null) return false;
        for (int i = 0; i < inventory.Count; i++)
        {
            if (inventory[i].obj == obj) return true;
        }
        return false;
    }

    // ==================================================
    // OUTLINE
    // ==================================================

    private void SetTarget(Interactable target)
    {
        if (target == currentTarget) return;

        ClearTarget();
        currentTarget = target;
        currentTarget.SetHighlight(true);
    }

    private void ClearTarget()
    {
        if (currentTarget != null)
        {
            currentTarget.SetHighlight(false);
        }
        currentTarget = null;
    }
}

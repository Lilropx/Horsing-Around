using System;
using UnityEngine;

/// <summary>
/// Túi đồ N ô (mặc định 3). Chỉ lưu dữ liệu + ô đang chọn; việc cầm/ẩn/thả vật do PlayerInteract làm.
/// Đồ ở ô đang chọn được cầm trên tay, đồ ở ô khác bị ẩn (SetActive false).
/// Phím 1/2/3 hoặc lăn chuột để đổi ô.
/// </summary>
public class PlayerInventory : MonoBehaviour
{
    public class Slot
    {
        public GameObject obj;
        public Rigidbody rb;
        public Collider[] colliders;
        public PickableItem item;
        public UsableItem usable;
        public int originalLayer;

        public bool IsEmpty => obj == null; // Unity-null: vật bị Destroy cũng tính là trống

        public void Clear()
        {
            obj = null; rb = null; colliders = null; item = null; usable = null;
        }
    }

    [SerializeField, Min(1)] private int slotCount = 3;

    /// <summary>Có thay đổi đồ hoặc ô đang chọn. HUD lắng nghe để vẽ lại.</summary>
    public event Action Changed;

    public int Count => slots.Length;
    public int ActiveIndex { get; private set; }
    public Slot Active => slots[ActiveIndex];
    public Slot this[int index] => slots[index];

    private Slot[] slots;

    private void Awake()
    {
        slots = new Slot[slotCount];
        for (int i = 0; i < slots.Length; i++) slots[i] = new Slot();
    }

    /// <summary>Ô để nhặt đồ: ưu tiên ô đang chọn, rồi ô trống đầu tiên. -1 = đầy.</summary>
    public int FindFreeSlot()
    {
        if (Active.IsEmpty) return ActiveIndex;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].IsEmpty) return i;
        }
        return -1;
    }

    public bool IsFull => FindFreeSlot() < 0;

    // Các hàm dưới đây chỉ PlayerInteract gọi (nó lo phần vật lý)
    internal void SetActiveIndex(int index)
    {
        index = (index % slots.Length + slots.Length) % slots.Length;
        if (index == ActiveIndex) return;
        ActiveIndex = index;
        Changed?.Invoke();
    }

    internal void NotifyChanged() => Changed?.Invoke();
}

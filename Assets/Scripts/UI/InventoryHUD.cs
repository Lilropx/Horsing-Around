using UnityEngine;

/// <summary>Hiện túi đồ (góc phải dưới). Mỗi ô là 1 InventorySlotUI, thứ tự trùng ô trong PlayerInventory.</summary>
public class InventoryHUD : MonoBehaviour
{
    [Tooltip("Để trống = tự tìm trong scene")]
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private InventorySlotUI[] slots;

    private void Start()
    {
        if (inventory == null) inventory = FindFirstObjectByType<PlayerInventory>();
        if (inventory == null)
        {
            Debug.LogWarning("InventoryHUD: không tìm thấy PlayerInventory.", this);
            return;
        }

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null) slots[i].Setup(i + 1);
        }

        inventory.Changed += Refresh;
        Refresh();
    }

    private void OnDestroy()
    {
        if (inventory != null) inventory.Changed -= Refresh;
    }

    private void Refresh()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == null) continue;

            bool exists = i < inventory.Count;
            slots[i].gameObject.SetActive(exists);
            if (!exists) continue;

            PlayerInventory.Slot s = inventory[i];
            slots[i].Show(s.IsEmpty ? null : s.item, i == inventory.ActiveIndex);
        }
    }
}

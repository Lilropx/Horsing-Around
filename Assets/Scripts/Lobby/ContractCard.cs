using TMPro;
using UnityEngine;

/// <summary>Một tờ hợp đồng ghim trên bảng trong xe tải: nhìn + [E] để chọn. Tờ đang chọn sáng lên, có dấu đỏ.</summary>
public class ContractCard : Interactable
{
    [SerializeField] private TMP_Text text;
    [SerializeField] private Renderer paper;
    [SerializeField] private GameObject selectedStamp;

    private LobbyDirector director;
    private int index;
    private MaterialPropertyBlock mpb;
    private string house = "";

    public void Init(LobbyDirector d, int i)
    {
        director = d;
        index = i;
    }

    public override string OnLook() => $"[E] Choose contract: {house}";

    protected override void Interact() => director?.Select(index);

    public void Show(LobbyDirector.Contract c, bool selected)
    {
        house = c.House;
        if (text != null)
        {
            LevelPlan.Recipe r = c.Recipe;
            string head = r == null ? $"CONTRACT #{index + 1}" : $"LEVEL {r.number}";
            string kind = r != null ? $"<size=80%>{r.stage}</size>\n" : "";
            text.text = $"<size=120%><b>{head}</b></size>\n{kind}\n<b>{c.House}</b>\n\n" +
                        $"Danger: <b>{c.Danger}</b>\nPay: <b>~${c.EstimatedPay}</b>";
        }
        if (selectedStamp != null) selectedStamp.SetActive(selected);
        if (paper != null)
        {
            mpb ??= new MaterialPropertyBlock();
            paper.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", selected ? new Color(1f, 0.97f, 0.82f) : new Color(0.78f, 0.75f, 0.68f));
            paper.SetPropertyBlock(mpb);
        }
    }
}

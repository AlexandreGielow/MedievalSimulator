using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Medieval Tavern / Alehouse that periodically consumes surplus Food (cider/ale abstraction)
/// to grant a steady Approval bonus (+12 at Lv.1, +16 at Lv.2, +20 at Lv.3) in VillageApprovalManager,
/// letting late-game villages run High taxes without tanking immigration.
/// </summary>
[RequireComponent(typeof(EntityLevel))]
public class TavernBuilding : MonoBehaviour
{
    public static readonly List<TavernBuilding> ActiveTaverns = new List<TavernBuilding>(8);

    [Header("References")]
    public EntityLevel entityLevel;

    [Header("Alehouse Tuning")]
    [Min(1)] public int dailyFoodConsumption = 2;
    public int[] approvalBonusPerLevel = { 12, 16, 20 };

    [Header("Runtime State")]
    [SerializeField] private bool isServing = true;

    public bool IsServing => isServing;

    public int CurrentApprovalBonus
    {
        get
        {
            if (!isServing || !isActiveAndEnabled) return 0;
            int lvl = entityLevel != null ? entityLevel.level : 1;
            int idx = Mathf.Clamp(lvl - 1, 0, approvalBonusPerLevel.Length - 1);
            return approvalBonusPerLevel[idx];
        }
    }

    public string StatusLabel => isServing ? $"Serving (+{CurrentApprovalBonus} Approval)" : "Low Stock (Needs surplus Food)";

    public static int GetTotalTavernApprovalBonus()
    {
        int best = 0;
        for (int i = ActiveTaverns.Count - 1; i >= 0; i--)
        {
            TavernBuilding t = ActiveTaverns[i];
            if (t == null)
            {
                ActiveTaverns.RemoveAt(i);
                continue;
            }
            if (t.isActiveAndEnabled && t.IsServing)
            {
                best = Mathf.Max(best, t.CurrentApprovalBonus);
            }
        }
        return best;
    }

    private void Awake()
    {
        if (entityLevel == null) entityLevel = GetComponent<EntityLevel>();
    }

    private void OnEnable()
    {
        if (!ActiveTaverns.Contains(this)) ActiveTaverns.Add(this);
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnDayChanged -= HandleDayChanged;
            TimeManager.Instance.OnDayChanged += HandleDayChanged;
        }
        EvaluateStockImmediate();
    }

    private void OnDisable()
    {
        ActiveTaverns.Remove(this);
        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.OnDayChanged -= HandleDayChanged;
        }
    }

    private void EvaluateStockImmediate()
    {
        VillageFoodManager fm = VillageFoodManager.Instance;
        int totalFood = fm != null ? fm.GetTotalVillageFood() : VillageStockpile.GetTotal(ResourceType.Food);
        isServing = totalFood >= dailyFoodConsumption;
    }

    private void HandleDayChanged(int month, int day)
    {
        VillageFoodManager fm = VillageFoodManager.Instance;
        int totalFood = fm != null ? fm.GetTotalVillageFood() : VillageStockpile.GetTotal(ResourceType.Food);
        int dailyNeed = fm != null ? fm.GetDailyFoodDemand() : 0;

        // Only brew/serve when we have enough food above immediate starvation risk.
        if (totalFood >= dailyFoodConsumption && (fm == null || !fm.IsStarving) && totalFood >= dailyNeed)
        {
            if (fm != null) fm.ConsumeVillageFood(dailyFoodConsumption);
            else VillageStockpile.Remove(ResourceType.Food, dailyFoodConsumption);
            isServing = true;
        }
        else
        {
            isServing = false;
        }

        if (VillageApprovalManager.Instance != null)
        {
            VillageApprovalManager.Instance.RecalculateApproval();
        }
    }
}

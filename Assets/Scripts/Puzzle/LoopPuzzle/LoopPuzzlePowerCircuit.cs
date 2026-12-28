using System;
using UnityEngine;

[Serializable]
public struct SwitchRequirement
{
    [Tooltip("Индекс рубильника (0 = S1).")]
    public int switchIndex;
    [Tooltip("Нужное состояние рубильника.")]
    public bool mustBeOn;
}

[Serializable]
public struct SpotlightActivationRule
{
    [Tooltip("ВСЕ условия должны совпасть (AND). Пустой массив = всегда активен.")]
    public SwitchRequirement[] requirements;
}

[Serializable]
public struct SpotlightPowerConfig
{
    public PaintingSpotlight spotlight;
    [Tooltip("Хотя бы ОДНО правило должно совпасть (OR).")]
    public SpotlightActivationRule[] activationRules;
}

[Serializable]
public struct SwitchAdjacency
{
    [Tooltip("Индексы других рубильников, которые переключаются вместе с этим.")]
    public int[] neighborIndices;
}

/// <summary>
/// Единый компонент панели рубильников S1–S5:
///   — S1–S5: Lights Out каскад, все доступны игроку сразу (после включения
///         общего электричества в здании — гейт через LoopPuzzleController/IPowerConsumer).
///   — L1–L4: питание по OR-of-AND правилам, настраивается в Инспекторе.
/// </summary>
public class LoopPuzzlePowerCircuit : MonoBehaviour
{
    [Header("Рубильники (S1…S5)")]
    [SerializeField] private LoopPuzzleButton[] _switches;

    [Header("Логика питания прожекторов")]
    [SerializeField] private SpotlightPowerConfig[] _spotlightConfigs;

    [Header("Lights Out — смежность S1–S5")]
    [Tooltip("Настраивается через матрицу в Инспекторе.")]
    [SerializeField] private SwitchAdjacency[] _adjacency;

    /// <summary>Срабатывает при любом изменении питания прожекторов.</summary>
    public event Action OnPowerChanged;

    private bool _processingCascade;

    private int SwitchCountInternal =>
        _switches != null ? _switches.Length : 0;

    // ── Lifecycle ──────────────────────────────────────────────────────────────

    private void Awake()
    {
        // Подписка на S1–S5 — Lights Out каскад.
        for (int i = 0; i < SwitchCountInternal; i++)
        {
            int index = i;
            if (_switches[i] != null)
                _switches[i].OnToggled += _ => HandlePuzzleSwitchToggled(index);
        }
    }

    private void Start() => EvaluateAndApply();

    // ── Input handling ─────────────────────────────────────────────────────────

    /// <summary>Один из S1–S5 нажат — применить Lights Out каскад и пересчитать питание.</summary>
    private void HandlePuzzleSwitchToggled(int switchIndex)
    {
        if (_processingCascade) return;
        ApplyCascade(switchIndex);
        EvaluateAndApply();
    }

    private void ApplyCascade(int switchIndex)
    {
        if (_adjacency == null || switchIndex >= _adjacency.Length) return;
        if (_adjacency[switchIndex].neighborIndices == null) return;

        _processingCascade = true;
        foreach (int nb in _adjacency[switchIndex].neighborIndices)
            if (nb >= 0 && nb < SwitchCountInternal)
                _switches[nb]?.ToggleSilent();
        _processingCascade = false;
    }

    // ── Power evaluation ───────────────────────────────────────────────────────

    /// <summary>Пересчитывает и применяет питание всех прожекторов.</summary>
    public void EvaluateAndApply()
    {
        foreach (var config in _spotlightConfigs)
        {
            if (config.spotlight == null) continue;
            bool powered = EvaluateSpotlight(config, GetSwitchState);
            config.spotlight.SetPowered(powered);
        }

        OnPowerChanged?.Invoke();
    }

    private bool EvaluateSpotlight(SpotlightPowerConfig config, Func<int, bool> getState)
    {
        if (config.activationRules == null || config.activationRules.Length == 0) return true;
        foreach (var rule in config.activationRules)
            if (EvaluateRule(rule, getState)) return true; // OR
        return false;
    }

    private bool EvaluateRule(SpotlightActivationRule rule, Func<int, bool> getState)
    {
        if (rule.requirements == null || rule.requirements.Length == 0) return true;
        foreach (var req in rule.requirements)
            if (getState(req.switchIndex) != req.mustBeOn) return false; // AND
        return true;
    }

    // ── Switch state API ───────────────────────────────────────────────────────

    /// <summary>Возвращает текущее состояние рубильника по индексу.</summary>
    public bool GetSwitchState(int index)
    {
        if (index < 0 || index >= _switches.Length) return false;
        return _switches[index] != null && _switches[index].IsActive;
    }

    /// <summary>Возвращает состояния всех рубильников для сохранения.</summary>
    public bool[] GetAllSwitchStates()
    {
        var states = new bool[_switches.Length];
        for (int i = 0; i < _switches.Length; i++)
            states[i] = _switches[i] != null && _switches[i].IsActive;
        return states;
    }

    /// <summary>Восстанавливает состояния рубильников из сохранения без событий.</summary>
    public void RestoreSwitchStates(bool[] states)
    {
        for (int i = 0; i < _switches.Length && i < states.Length; i++)
            _switches[i]?.SetStateSilent(states[i]);
        EvaluateAndApply();
    }

    /// <summary>Устанавливает состояние рубильника по индексу без событий и каскада (для читов).</summary>
    public void SetSwitchSilent(int index, bool state)
    {
        if (index < 0 || index >= _switches.Length) return;
        _switches[index]?.SetStateSilent(state);
    }

    // ── Editor utilities ───────────────────────────────────────────────────────

    /// <summary>Locks all switches. Called when the puzzle is solved.</summary>
    public void LockAllSwitches()
    {
        if (_switches == null) return;
        foreach (var sw in _switches)
            sw?.SetLocked(true);
    }

    public int SwitchCount          => SwitchCountInternal;
    public int SpotlightConfigCount => _spotlightConfigs != null ? _spotlightConfigs.Length : 0;
    public SwitchAdjacency[] Adjacency            => _adjacency;

    public SpotlightPowerConfig GetSpotlightConfig(int i) => _spotlightConfigs[i];

    /// <summary>Строит матрицу смежности для S1–S5. Используется редактором (GF(2) анализ).</summary>
    public bool[,] BuildAdjacencyMatrix()
    {
        int n = SwitchCountInternal;
        var A = new bool[n, n];
        for (int i = 0; i < n; i++) A[i, i] = true;
        if (_adjacency == null) return A;

        for (int i = 0; i < Mathf.Min(n, _adjacency.Length); i++)
        {
            if (_adjacency[i].neighborIndices == null) continue;
            foreach (int nb in _adjacency[i].neighborIndices)
            {
                if (nb < 0 || nb >= n || nb == i) continue;
                A[nb, i] = true;
                A[i, nb] = true;
            }
        }
        return A;
    }

    /// <summary>Проверяет решаемость при гипотетическом состоянии S1–S5. Используется редактором.</summary>
    public bool CheckAllPoweredWith(bool[] switchStates)
    {
        bool StateResolver(int i) => i >= 0 && i < switchStates.Length && switchStates[i];
        foreach (var config in _spotlightConfigs)
            if (!EvaluateSpotlight(config, StateResolver)) return false;
        return true;
    }
}

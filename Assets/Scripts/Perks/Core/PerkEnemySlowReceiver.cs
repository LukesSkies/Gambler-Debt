/// Combines temporary slows from different perks and restores enemy speed as they expire.
/// The NavMeshAgent supplies the normal speed. Each perk keeps its own multiplier and expiry time.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DefaultExecutionOrder(10000)]
[RequireComponent(typeof(NavMeshAgent))]
[DisallowMultipleComponent]
public class PerkEnemySlowReceiver : MonoBehaviour
{
    private struct SlowEffect
    {
        public float ExpiresAt;
        public float SpeedMultiplier;
    }

    private NavMeshAgent agent;
    private readonly Dictionary<PerkEffectType, SlowEffect> activeSlows =
        new Dictionary<PerkEffectType, SlowEffect>();

    private float baseSpeed;
    private float lastAppliedSpeed;
    private bool hasAppliedSpeed;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    private void Start()
    {
        if (agent != null)
        {
            baseSpeed = agent.speed;
            lastAppliedSpeed = agent.speed;
            hasAppliedSpeed = true;
        }
    }

    // Treat calls without an explicit perk source as Draft Dodger.
    public void ApplySlow(float duration, float speedMultiplier)
    {
        ApplySlow(duration, speedMultiplier, PerkEffectType.DraftDodger);
    }

    // Track expiry by source so refreshing one slow leaves other perks intact.
    public void ApplySlow(float duration, float speedMultiplier, PerkEffectType source)
    {
        if (agent == null || duration <= 0f)
            return;

        speedMultiplier = Mathf.Clamp(speedMultiplier, 0.05f, 1f);
        if (source == PerkEffectType.None)
            source = PerkEffectType.DraftDodger;

        float expiry = Time.time + duration;
        if (activeSlows.TryGetValue(source, out SlowEffect existing))
        {
            existing.ExpiresAt = Mathf.Max(existing.ExpiresAt, expiry);
            existing.SpeedMultiplier = Mathf.Min(existing.SpeedMultiplier, speedMultiplier);
            activeSlows[source] = existing;
        }
        else
        {
            activeSlows.Add(source, new SlowEffect
            {
                ExpiresAt = expiry,
                SpeedMultiplier = speedMultiplier
            });
        }
    }

    // Clear every active slow and restore the agent's base speed.
    public void ClearSlow()
    {
        activeSlows.Clear();
        RestoreOrRecalculateSpeed();
    }

    // Remove one perk's slow and immediately reapply any remaining speed modifiers.
    public void ClearSlow(PerkEffectType source)
    {
        activeSlows.Remove(source);
        RestoreOrRecalculateSpeed();
    }

    // Apply the remaining slow after the enemy sets its movement speed.
    private void LateUpdate()
    {
        if (agent == null || !agent.enabled)
            return;

        if (!hasAppliedSpeed)
        {
            baseSpeed = agent.speed;
            lastAppliedSpeed = agent.speed;
            hasAppliedSpeed = true;
        }
        else if (Mathf.Abs(agent.speed - lastAppliedSpeed) > 0.001f)
        {
            baseSpeed = agent.speed;
        }

        float combinedMultiplier = 1f;
        List<PerkEffectType> expired = null;
        foreach (KeyValuePair<PerkEffectType, SlowEffect> pair in activeSlows)
        {
            if (Time.time >= pair.Value.ExpiresAt)
            {
                if (expired == null)
                    expired = new List<PerkEffectType>();
                expired.Add(pair.Key);
                continue;
            }

            combinedMultiplier = Mathf.Min(combinedMultiplier, pair.Value.SpeedMultiplier);
        }

        if (expired != null)
        {
            for (int i = 0; i < expired.Count; i++)
                activeSlows.Remove(expired[i]);
        }

        agent.speed = Mathf.Max(0f, baseSpeed * combinedMultiplier);
        lastAppliedSpeed = agent.speed;
    }

    // Apply remaining multipliers to the base speed so repeated updates do not compound the slow.
    private void RestoreOrRecalculateSpeed()
    {
        if (agent == null || !agent.enabled)
            return;

        float combinedMultiplier = 1f;
        foreach (SlowEffect effect in activeSlows.Values)
        {
            if (Time.time < effect.ExpiresAt)
                combinedMultiplier = Mathf.Min(combinedMultiplier, effect.SpeedMultiplier);
        }

        agent.speed = Mathf.Max(0f, baseSpeed * combinedMultiplier);
        lastAppliedSpeed = agent.speed;
    }
}
using UnityEngine;

/// <summary>
/// "Fail loudly" helper: checks an Inspector reference in Awake and logs a clear
/// error that names the object, the component and the field.
/// </summary>
public static class Guard
{
    /// <summary>
    /// Returns true if <paramref name="value"/> is assigned. Otherwise logs an error
    /// (click it in the Console to select the object) and disables the component.
    /// Combine several checks with '&amp;' (not '&amp;&amp;') so every missing field is reported.
    /// </summary>
    public static bool Assigned(MonoBehaviour owner, Object value, string fieldName)
    {
        if (value != null) return true;

        Debug.LogError(
            $"[{owner.GetType().Name}] on '{owner.gameObject.name}': field '{fieldName}' is not assigned in the Inspector.",
            owner);
        owner.enabled = false;
        return false;
    }
}

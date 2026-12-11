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

        Report(owner, fieldName, "is not assigned");
        owner.enabled = false;
        return false;
    }

    /// <summary>
    /// The same error, but the component keeps running: for references the script already works
    /// around when they are missing.
    /// </summary>
    public static void Present(MonoBehaviour owner, Object value, string fieldName)
    {
        if (value == null) Report(owner, fieldName, "is not assigned");
    }

    /// <summary>Like <see cref="Present"/>, for a list that needs at least one entry.</summary>
    public static void Filled(MonoBehaviour owner, System.Array values, string fieldName)
    {
        if (values == null || values.Length == 0) Report(owner, fieldName, "is empty");
    }

    static void Report(MonoBehaviour owner, string fieldName, string problem) =>
        Debug.LogError($"[{owner.GetType().Name}] on '{owner.gameObject.name}': field '{fieldName}' {problem} in the Inspector.", owner);
}

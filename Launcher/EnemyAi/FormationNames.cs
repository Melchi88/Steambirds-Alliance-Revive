namespace SteambirdsLauncher.EnemyAi;

// Small helpers for naming and turning the copies of a formation piece (the "Repeat..." button of the Members tab).
internal static class FormationNames
{
    // The name with the number at its end one higher, keeping its width: number01 -> number02, m9 -> m10, pod -> pod_2.
    public static string CountedUp(string name)
    {
        string text = (name ?? "").Trim();
        if (text.Length == 0) return "m2";
        int start = text.Length;
        while (start > 0 && char.IsDigit(text[start - 1])) start--;
        if (start == text.Length) return text + "_2";
        string digits = text.Substring(start);
        if (!long.TryParse(digits, out long value)) return text + "_2";
        return text.Substring(0, start) + (value + 1).ToString().PadLeft(digits.Length, '0');
    }

    // An angle turned by a step, kept in the range the editor allows (-360 to 360).
    public static float TurnAngle(float angle, float step)
    {
        float next = angle + step;
        while (next > 360f) next -= 360f;
        while (next < -360f) next += 360f;
        return next;
    }
}

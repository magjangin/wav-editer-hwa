using System;
using System.Text;

namespace PowerRenameAvalonia.Services;

internal static class NameText
{
    /// <summary>
    /// 글자를 합친 모양(NFC)으로 맞춘다. 맥에서 만든 파일 이름은 "꺾"이 자모로 풀려 있어(NFD),
    /// 화면에는 똑같이 보여도 그대로 비교하면 다른 글자가 된다.
    /// </summary>
    public static string Compose(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        if (Ascii.IsValid(text)) return text;
        try { return text.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException) { return text; } // 짝이 안 맞는 서로게이트가 든 이름은 그대로 비교한다.
    }
}

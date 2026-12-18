// Text sanitation: remove line breaks and other control characters, trim, and cap length.
public static class PlainText
{
	// Line breaks and other control characters are replaced with spaces, and the result is trimmed and capped at maxLength.
	public static string OneLine(string text, int maxLength)
	{
		char[] chars = text.ToCharArray();
		for (int i = 0; i < chars.Length; i++)
		{
			if (char.IsControl(chars[i]))
				chars[i] = ' ';
		}

		string cleaned = new string(chars).Trim();
		if (cleaned.Length > maxLength)
			cleaned = cleaned.Substring(0, maxLength);
		return cleaned;
	}
}

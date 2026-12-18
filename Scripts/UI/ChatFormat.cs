// How a chat message reads, same in the lobby and in match:
// Channel and sender on one row, the message under them.
public static class ChatFormat
{
	public static string Line(ChatManager.Message message)
	{
		string channel = message.TeamOnly ? "[TEAM]" : "[ALL]";
		return $"{channel} {message.Sender}:\n{message.Text}";
	}
}

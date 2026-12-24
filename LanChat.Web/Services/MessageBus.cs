using LanChat.Contracts;

namespace LanChat.Web.Services;

public sealed class MessageBus
{
    public event Action<Guid, MessageDto>? MessageReceived;
    public void Publish(IEnumerable<Guid> users, MessageDto message)
    {
        foreach (var userId in users.Distinct()) MessageReceived?.Invoke(userId, message);
    }
}

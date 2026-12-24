using LanChat.Contracts;
using LanChat.Server;
using Microsoft.EntityFrameworkCore;

namespace LanChat.Web.Services;

public sealed class WebChatService(DbContextOptions<ChatDbContext> options, MessageBus bus)
{
    public async Task EnsureUserAsync(Guid userId)
    {
        await using var db = new ChatDbContext(options);
        if (!await db.Chats.AnyAsync(x => x.Id == WellKnown.GeneralChatId))
        {
            db.Chats.Add(new ChatEntity { Id = WellKnown.GeneralChatId });
            await db.SaveChangesAsync();
        }
        if (!await db.ChatMembers.AnyAsync(x => x.ChatId == WellKnown.GeneralChatId && x.UserId == userId))
        {
            db.ChatMembers.Add(new ChatMemberEntity { ChatId = WellKnown.GeneralChatId, UserId = userId });
            await db.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<ChatSummary>> ChatsAsync(Guid userId)
    {
        await using var db = new ChatDbContext(options);
        await EnsureUserAsync(userId);
        var members = await db.ChatMembers.Include(x => x.Chat).ThenInclude(x => x.Members).ThenInclude(x => x.User)
            .Where(x => x.UserId == userId).ToListAsync();
        var result = new List<ChatSummary>();
        foreach (var member in members)
        {
            var chat = member.Chat;
            var last = await db.Messages.Where(x => x.ChatId == chat.Id).OrderByDescending(x => x.SentAt).FirstOrDefaultAsync();
            if (chat.Id == WellKnown.GeneralChatId)
                result.Add(new ChatSummary(chat.Id, WellKnown.GeneralChatName, null, last?.Text, last?.SentAt, member.IsPinned, Guid.Empty));
            else if (chat.IsGroup)
                result.Add(new ChatSummary(chat.Id, chat.Name ?? "Група", null, last?.Text, last?.SentAt, member.IsPinned,
                    Guid.Empty, true, chat.OwnerId, chat.Members.Count));
            else
            {
                var peer = chat.Members.FirstOrDefault(x => x.UserId != userId)?.User;
                result.Add(new ChatSummary(chat.Id, peer?.DisplayName ?? "Чат", peer?.AvatarKey, last?.Text, last?.SentAt,
                    member.IsPinned, peer?.Id ?? Guid.Empty));
            }
        }
        return result.OrderByDescending(x => x.IsPinned).ThenByDescending(x => x.LastMessageAt).ToArray();
    }

    public async Task<Guid> StartChatAsync(Guid userId, string userName)
    {
        await using var db = new ChatDbContext(options);
        var peer = await db.Users.SingleOrDefaultAsync(x => x.UserName == userName.Trim())
            ?? throw new InvalidOperationException("Користувача не знайдено.");
        if (peer.Id == userId) throw new InvalidOperationException("Не можна створити чат із собою.");
        var chat = await db.Chats.Where(c => !c.IsGroup && c.Id != WellKnown.GeneralChatId && c.Members.Count == 2
            && c.Members.Any(m => m.UserId == userId) && c.Members.Any(m => m.UserId == peer.Id)).FirstOrDefaultAsync();
        if (chat is not null) return chat.Id;
        chat = new ChatEntity();
        db.Chats.Add(chat);
        db.ChatMembers.AddRange(new ChatMemberEntity { Chat = chat, UserId = userId }, new ChatMemberEntity { Chat = chat, UserId = peer.Id });
        await db.SaveChangesAsync();
        return chat.Id;
    }

    public async Task<IReadOnlyList<MessageDto>> HistoryAsync(Guid userId, Guid chatId)
    {
        await using var db = new ChatDbContext(options);
        if (!await db.ChatMembers.AnyAsync(x => x.UserId == userId && x.ChatId == chatId)) throw new UnauthorizedAccessException();
        return await db.Messages.Include(x => x.Sender).Where(x => x.ChatId == chatId).OrderByDescending(x => x.SentAt).Take(300)
            .OrderBy(x => x.SentAt).Select(x => new MessageDto(x.Id, x.ChatId, x.SenderId, x.Sender.DisplayName, x.Text, x.SentAt)).ToListAsync();
    }

    public async Task<MessageDto> SendAsync(Guid userId, Guid chatId, string text)
    {
        await using var db = new ChatDbContext(options);
        text = text.Trim();
        if (text.Length is 0 or > 4000) throw new InvalidOperationException("Повідомлення має містити до 4000 символів.");
        if (!await db.ChatMembers.AnyAsync(x => x.UserId == userId && x.ChatId == chatId)) throw new UnauthorizedAccessException();
        var sender = await db.Users.SingleAsync(x => x.Id == userId);
        var entity = new MessageEntity { ChatId = chatId, SenderId = userId, Text = text };
        db.Messages.Add(entity);
        await db.SaveChangesAsync();
        var recipients = await db.ChatMembers.Where(x => x.ChatId == chatId).Select(x => x.UserId).ToListAsync();
        var dto = new MessageDto(entity.Id, chatId, userId, sender.DisplayName, text, entity.SentAt);
        bus.Publish(recipients, dto);
        return dto;
    }

    public async Task PinAsync(Guid userId, Guid chatId)
    {
        await using var db = new ChatDbContext(options);
        var member = await db.ChatMembers.SingleOrDefaultAsync(x => x.UserId == userId && x.ChatId == chatId)
            ?? throw new UnauthorizedAccessException();
        member.IsPinned = !member.IsPinned;
        await db.SaveChangesAsync();
    }
}

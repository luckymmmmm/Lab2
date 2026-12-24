using System.Security.Claims;
using System.Security.Cryptography;
using LanChat.Server;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LanChat.Web.Pages.Account;

public sealed class LoginModel(ChatDbContext db) : PageModel
{
    [BindProperty] public string UserName { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    public async Task<IActionResult> OnPostAsync()
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.UserName == UserName.Trim());
        if (user is null || !CryptographicOperations.FixedTimeEquals(user.PasswordHash, Hash(Password, user.PasswordSalt)))
        { ModelState.AddModelError("", "Неправильний логін або пароль."); return Page(); }
        await SignInAsync(user.Id, user.UserName, user.DisplayName);
        return LocalRedirect("/chat");
    }
    private async Task SignInAsync(Guid id, string name, string displayName)
    {
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Name, name), new Claim("display_name", displayName) };
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
    }
    private static byte[] Hash(string password, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(password, salt, 310_000, HashAlgorithmName.SHA256, 32);
}

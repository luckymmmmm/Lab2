using System.Security.Claims;
using System.Security.Cryptography;
using LanChat.Server;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LanChat.Web.Pages.Account;

public sealed class RegisterModel(ChatDbContext db) : PageModel
{
    [BindProperty] public string UserName { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public string ConfirmPassword { get; set; } = "";
    public async Task<IActionResult> OnPostAsync()
    {
        var name = UserName.Trim();
        if (name.Length is < 3 or > 32) ModelState.AddModelError(nameof(UserName), "Логін має містити 3–32 символи.");
        if (Password.Length is < 8 or > 128) ModelState.AddModelError(nameof(Password), "Пароль має містити 8–128 символів.");
        if (Password != ConfirmPassword) ModelState.AddModelError(nameof(ConfirmPassword), "Паролі не збігаються.");
        if (await db.Users.AnyAsync(x => x.UserName == name)) ModelState.AddModelError(nameof(UserName), "Цей логін уже зайнятий.");
        if (!ModelState.IsValid) return Page();
        var salt = RandomNumberGenerator.GetBytes(16);
        var user = new UserEntity { UserName = name, DisplayName = name, PasswordSalt = salt, PasswordHash = Hash(Password, salt) };
        db.Users.Add(user); await db.SaveChangesAsync();
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, name), new Claim("display_name", name) };
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        return LocalRedirect("/chat");
    }
    private static byte[] Hash(string password, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(password, salt, 310_000, HashAlgorithmName.SHA256, 32);
}

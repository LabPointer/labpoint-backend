using Backend.Handler;
using Backend.Services;
using DTOs.Auth;
using DTOs.Error;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Models;
using Models.Account;
using PostQuantum.Identity.Tokens;
using Services;

namespace Backend.Controllers;

[ApiController]
[Route("auth")]
public class AuthController(
    UserManager<AccountModel> userManager,
    SignInManager<AccountModel> signInManager,
    IBackgroundTaskService queueService,
    IOptions<FrontendSettings> frontend,
    IPostQuantumTokenService<AccountModel> postQuantumTokenService,
    IOptions<PostQuantumJwtSettings> postQuantumJwt) : ControllerBase
{
    /// <summary>
    /// Registrar
    /// </summary>
    /// <remarks>
    /// Registra um novo usuário com a role "User" e envia um e-mail de confirmação.
    /// Apenas um Admin/Root autenticado pode definir outra role através do campo "role".
    /// </remarks>
    [HttpPost("sign-up")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErroResponseDTO), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PostSignUp([FromBody] SignUpRequestDTO body)
    {
        if (await userManager.Users.AnyAsync(u => u.Registration == body.Registration))
            throw new BadRequestException("Matrícula já cadastrada.");

        var user = new AccountModel
        {
            UserName = body.Username,
            Registration = body.Registration,
            Email = body.Email
        };

        var result = await userManager.CreateAsync(user, body.Password);
        if (!result.Succeeded)
            throw new BadRequestException($"Erro ao criar usuário. {string.Join(", ", result.Errors.Select(e => e.Description))}");

        await userManager.AddToRoleAsync(user, "User");

        await SendEmailConfirmAsync(user);

        return Ok();
    }

    /// <summary>
    /// Confirmar e-mail
    /// </summary>
    /// <remarks>Rota aberta pelo link enviado por e-mail após o cadastro.</remarks>
    [HttpGet("confirm-email", Name = "ConfirmEmail")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErroResponseDTO), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetConfirmEmail([FromQuery] ConfirmEmailRequestDTO query)
    {
        var user = await userManager.FindByIdAsync(query.UserId);
        if (user is null)
            throw new BadRequestException("Token inválido ou expirado.");

        var result = await userManager.ConfirmEmailAsync(user, query.Token);
        if (!result.Succeeded)
            throw new BadRequestException($"Token inválido ou expirado. {string.Join(", ", result.Errors.Select(e => e.Description))}");

        return Ok();
    }

    /// <summary>
    /// Reenviar confirmação de e-mail
    /// </summary>
    /// <remarks>Responde sempre 202, exista a conta ou não, para não revelar quais e-mails estão cadastrados.</remarks>
    [HttpPost("resend-confirmation")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> PostResendConfirmation([FromBody] EmailRequestDTO body)
    {
        var user = await userManager.FindByEmailAsync(body.Email);

        if (user is not null && !user.EmailConfirmed)
        {
            await SendEmailConfirmAsync(user);
        }

        return Accepted();
    }

    /// <summary>
    /// Entrar
    /// </summary>
    /// <remarks>Autentica por matrícula e senha, grava o cookie de sessão e devolve um bearer token ML-DSA-65.</remarks>
    [HttpPost("sign-in")]
    [ProducesResponseType(typeof(SignInResponseDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErroResponseDTO), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ErroResponseDTO), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> PostSignIn([FromBody] SignInRequestDTO body)
    {
        var user = await userManager.Users.FirstOrDefaultAsync(u => u.Registration == body.Registration);
        if (user is null)
            throw new UnauthorizedException("Matrícula ou senha incorretos.");

        var result = await signInManager.PasswordSignInAsync(
            user, body.Password, body.RememberMe, lockoutOnFailure: true);

        if (result.IsLockedOut)
            throw new ForbiddenException("Conta temporariamente bloqueada por excesso de tentativas. Tente novamente mais tarde.");

        if (result.IsNotAllowed)
            throw new ForbiddenException("Confirme seu e-mail antes de entrar.");

        if (!result.Succeeded)
            throw new UnauthorizedException("Matrícula ou senha incorretos.");

        var roles = await userManager.GetRolesAsync(user);
        AuthInfoCookie.Write(HttpContext, user.UserName, user.Registration, roles);

        var accessToken = await postQuantumTokenService.CreateTokenAsync(user, HttpContext.RequestAborted);
        return Ok(new SignInResponseDTO(
            accessToken,
            "Bearer",
            checked(postQuantumJwt.Value.LifetimeMinutes * 60)));
    }

    /// <summary>
    /// Sair
    /// </summary>
    /// <remarks>Remove o cookie de sessão.</remarks>
    [HttpPost("sign-out")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> PostSignOut()
    {
        // SignOutAsync já apaga o auth-session com os mesmos atributos (SameSite/Secure) com que ele foi criado.
        await signInManager.SignOutAsync();
        AuthInfoCookie.Delete(HttpContext);
        return Ok();
    }

    /// <summary>
    /// Solicitar redefinição de senha
    /// </summary>
    /// <remarks>Envia um e-mail com o link para o front-end. Responde sempre 202, exista a conta ou não.</remarks>
    [HttpPost("forgot-password")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ErroResponseDTO), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PostForgotPassword([FromBody] EmailRequestDTO body)
    {
        var user = await userManager.FindByEmailAsync(body.Email);

        if (user is not null && user.EmailConfirmed)
        {
            await SendPasswordResetAsync(user);
        }

        return Accepted();
    }

    /// <summary>
    /// Redefinir senha
    /// </summary>
    /// <remarks>Troca a senha usando o token recebido por e-mail.</remarks>
    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErroResponseDTO), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PostResetPassword([FromBody] ResetPasswordRequestDTO body)
    {
        var user = await userManager.FindByEmailAsync(body.Email);
        if (user is null)
            throw new BadRequestException("Token inválido ou expirado.");

        var result = await userManager.ResetPasswordAsync(user, body.Token, body.NewPassword);
        if (!result.Succeeded)
            throw new BadRequestException($"Token inválido ou expirado. {string.Join(", ", result.Errors.Select(e => e.Description))}");

        return NoContent();
    }

    private async Task SendEmailConfirmAsync(AccountModel user)
    {
        var requestOrigin = Request.Headers.Origin.ToString();
        await queueService.EnqueueAsync(async (sp, ct) =>
        {
            var emailService = sp.GetRequiredService<IEmailSender<AccountModel>>();
            var userService = sp.GetRequiredService<UserManager<AccountModel>>();
            var token = await userService.GenerateEmailConfirmationTokenAsync(user);
            var link = $"{frontend.Value.ResolveUrl(requestOrigin)}/confirm-email?userId={user.Id}&token={Uri.EscapeDataString(token)}";

            await emailService.SendConfirmationLinkAsync(user, user.Email!, link);
        });
    }
    
    private async Task SendPasswordResetAsync(AccountModel user)
    {
        var requestOrigin = Request.Headers.Origin.ToString();
        await queueService.EnqueueAsync(async (sp, ct) =>
        {
            var emailService = sp.GetRequiredService<IEmailSender<AccountModel>>();
            var userService = sp.GetRequiredService<UserManager<AccountModel>>();
            var token = await userService.GeneratePasswordResetTokenAsync(user);
            var frontendUrl = frontend.Value.ResolveUrl(requestOrigin);
            var link = $"{frontendUrl}/reset-password" +
                       $"?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}";

            await emailService.SendPasswordResetLinkAsync(user, user.Email!, link);
        });
    }

    private static IdentityError Error(string code, string description) =>
        new() { Code = code, Description = description };

    private static IdentityError InvalidToken() =>
        Error("InvalidToken", "Token inválido ou expirado.");
}
namespace DTOs.Auth;

public record SignInResponseDTO(string AccessToken, string TokenType, int ExpiresIn);

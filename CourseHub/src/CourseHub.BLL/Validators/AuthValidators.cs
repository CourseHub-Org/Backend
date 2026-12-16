using FluentValidation;
using CourseHub.BLL.DTOs.Auth;
using CourseHub.Domain.Constants;

namespace CourseHub.BLL.Validators;

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.FullName).NotEmpty().Length(3, 150);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256)
            .Must(email => !string.IsNullOrWhiteSpace(email) && email.Trim().EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Email must end with @gmail.com.");
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).Matches("[A-Z]").Matches("[a-z]").Matches("[0-9]");
        RuleFor(x => x.StudentCode).NotEmpty().Matches("^\\d{8}$").WithMessage($"Student code must be exactly {Limits.StudentCodeLength} digits.");
        RuleFor(x => x.EnrollmentYear).InclusiveBetween((short)2015, (short)timeProvider.GetUtcNow().Year);
        RuleFor(x => x.SpecializationId).GreaterThan(0);
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty();
    }
}

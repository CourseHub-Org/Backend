using FluentValidation;
using CourseHub.BLL.DTOs.Auth;
using CourseHub.Domain.Constants;

namespace CourseHub.BLL.Validators;

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.FullName).NotEmpty().Length(3, 150)
            .Must(BeNameWithLettersAndDigits).WithMessage("The full name must contain letters, numbers and spaces, and at least one letter.");
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256)
            .Must(GmailAddress.IsValid)
            .WithMessage("Enter a valid Gmail address, such as name@gmail.com.");
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).Matches("\\A[A-Za-z]").WithMessage("The password must start with an English letter.")
            .Matches("[A-Z]").Matches("[a-z]").Matches("[0-9]");
        RuleFor(x => x.StudentCode).NotEmpty().Matches("\\A[0-9]{8}\\z").WithMessage($"Student code must be exactly {Limits.StudentCodeLength} digits.")
            .Must((request, code) => code is null || !System.Text.RegularExpressions.Regex.IsMatch(code, "\\A[0-9]{8}\\z")
                || code.StartsWith((request.EnrollmentYear % 100).ToString("D2", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
            .WithMessage("The first two student code digits must match the last two digits of the enrollment year.");
        RuleFor(x => x.EnrollmentYear).InclusiveBetween((short)2015, (short)timeProvider.GetUtcNow().Year);
        RuleFor(x => x.SpecializationId)
            .Must((request, specializationId) => GetCurrentLevel(request.EnrollmentYear, timeProvider.GetUtcNow().UtcDateTime) <= 2
                ? specializationId is null
                : specializationId is > 0)
            .WithMessage("Students in years 1 and 2 must not select a specialization. A specialization is required in years 3 and 4.");
    }

    private static int GetCurrentLevel(short enrollmentYear, DateTime utcNow)
    {
        var academicYear = utcNow.Month >= 9 ? utcNow.Year : utcNow.Year - 1;
        return Math.Clamp(academicYear - enrollmentYear + 1, 1, 4);
    }

    private static bool BeNameWithLettersAndDigits(string? name) =>
        !string.IsNullOrWhiteSpace(name) && System.Text.RegularExpressions.Regex.IsMatch(
            name.Trim(), @"\A(?=[\p{L}\p{Nd} ]*\p{L})[\p{L}\p{Nd}]+(?: [\p{L}\p{Nd}]+)*\z",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty();
    }
}

using FluentValidation;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Api.Validation;

public sealed class RecordOutputValidator : AbstractValidator<RecordOutput>
{
    public RecordOutputValidator()
    {
        RuleFor(x => x.BundleId).GreaterThan(0);
        RuleFor(x => x.OperationId).GreaterThan(0);
        RuleFor(x => x.WorkerId).GreaterThan(0);
        RuleFor(x => x.WorkDate).NotEmpty();
        RuleFor(x => x.GoodQuantity).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DefectQuantity).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Defects).Must(defects => defects is null || defects.Count <= 100)
            .WithMessage("An output entry supports up to 100 defect codes.");
    }
}

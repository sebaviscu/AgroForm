using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public interface IOnboardingService
    {
        Task<OperationResult<OnboardingDto>> ObtenerOnboardingAsync();
    }
}

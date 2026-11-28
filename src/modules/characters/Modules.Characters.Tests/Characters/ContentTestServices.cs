using Moq;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.TEST;

namespace Starlights.Modules.Characters.Tests.Characters;

internal static class ContentTestServices
{
    public static IServiceProvider Create(params IRulesetContentRegistration[] registrations)
    {
        var services = new Mock<IServiceProvider>();
        services.Setup(provider => provider.GetService(typeof(IEnumerable<IRulesetContentInterpreter<ContentPack>>)))
            .Returns(registrations.OfType<IRulesetContentInterpreter<ContentPack>>().ToArray());
        services.Setup(provider => provider.GetService(typeof(IEnumerable<IRulesetContentInterpreter<TestContentPack>>)))
            .Returns(registrations.OfType<IRulesetContentInterpreter<TestContentPack>>().ToArray());
        return services.Object;
    }
}

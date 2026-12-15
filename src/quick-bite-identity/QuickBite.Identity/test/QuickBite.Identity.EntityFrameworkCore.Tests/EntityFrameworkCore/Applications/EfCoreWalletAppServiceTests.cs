using QuickBite.Identity.Wallets;
using Xunit;

namespace QuickBite.Identity.EntityFrameworkCore.Applications;

[Collection(IdentityTestConsts.CollectionDefinitionName)]
public class EfCoreWalletAppServiceTests : WalletAppServiceTests<IdentityEntityFrameworkCoreTestModule>
{
}

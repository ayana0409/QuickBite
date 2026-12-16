using Volo.Abp.Settings;

namespace QuickBite.Identity.Settings;

public class IdentitySettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            new SettingDefinition(IdentitySettings.EnableCreditToPoint, "true"),
            new SettingDefinition(IdentitySettings.CreditToPointRate, "100000"),
            new SettingDefinition(IdentitySettings.EnablePointToCredit, "false"),
            new SettingDefinition(IdentitySettings.PointToCreditRate, "1000"),
            new SettingDefinition(IdentitySettings.MaxSingleCreditTopUp, "50000000"),
            new SettingDefinition(IdentitySettings.MaxSingleCreditDeduct, "20000000"),
            new SettingDefinition(IdentitySettings.MaxSingleConversionCredit, "10000000"),
            new SettingDefinition(IdentitySettings.MaxSinglePointOperation, "100000"),
            // Leave defaultValue null so WalletManager can fall back to environment configuration when not saved in DB.
            new SettingDefinition(IdentitySettings.EnableWelcomeBonus),
            new SettingDefinition(IdentitySettings.WelcomeBonusCredit),
            new SettingDefinition(IdentitySettings.WelcomeBonusPoints)
        );
    }
}

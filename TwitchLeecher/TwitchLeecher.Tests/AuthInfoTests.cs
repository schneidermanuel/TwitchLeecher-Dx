using System.Xml.Linq;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Services.Services;

namespace TwitchLeecher.Tests;

public class AuthInfoTests
{
    [Fact]
    public void Token_SurvivesSaveAndLoad()
    {
        XElement xml = new AuthInfo { AccessToken = "abc123" }.GetXml();

        // encrypted on Windows, plain text elsewhere
        Assert.Equal(OperatingSystem.IsWindows(), !xml.ToString().Contains("abc123"));
        Assert.Equal("abc123", AuthInfo.GetFromXml(xml).AccessToken);
    }

    [Fact]
    public void PlainTextFromOlderVersion_IsStillRead()
    {
        XElement xml = XElement.Parse("<Authentication><AccessToken>abc123</AccessToken></Authentication>");
        Assert.Equal("abc123", AuthInfo.GetFromXml(xml).AccessToken);
    }

    [Fact]
    public void TokenThatCannotBeDecrypted_MeansSignInAgain()
    {
        XElement xml = XElement.Parse("<Authentication><AccessToken Protected=\"DPAPI\">AAAA</AccessToken></Authentication>");
        Assert.Null(AuthInfo.GetFromXml(xml));
    }

    [Fact]
    public void SubOnlyToken_IsNeverWrittenOrRead()
    {
        XElement both = new AuthInfo { AccessToken = "abc123", AccessTokenSubOnly = "secret" }.GetXml();
        Assert.Equal("AccessToken", Assert.Single(both.Elements()).Name.LocalName);
        Assert.Null(AuthInfo.GetFromXml(both).AccessTokenSubOnly);

        Assert.Empty(new AuthInfo { AccessTokenSubOnly = "secret" }.GetXml().Elements());

        XElement old = XElement.Parse("<Authentication><AccessTokenSubOnly>secret</AccessTokenSubOnly></Authentication>");
        Assert.Null(AuthInfo.GetFromXml(old));
    }
}

public class RuntimeDataServiceTests
{
    [Fact]
    public void Save_KeepsTokenReadableByOwnerOnly()
    {
        string folder = Directory.CreateTempSubdirectory().FullName;

        try
        {
            string file = Path.Combine(folder, "runtime.xml");
            File.WriteAllText(file, "<RuntimeData><Authentication><AccessToken>abc123</AccessToken></Authentication></RuntimeData>");

            var service = new RuntimeDataService(new TempFolder(folder));
            service.RuntimeData.AuthInfo.AccessTokenSubOnly = "secret";
            service.Save();

            Assert.DoesNotContain("secret", File.ReadAllText(file));
            Assert.Equal("abc123", new RuntimeDataService(new TempFolder(folder)).RuntimeData.AuthInfo.AccessToken);

            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));

                File.Delete(file);
                service.Save();
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private class TempFolder(string folder) : IFolderService
    {
        public string GetAppDataFolder() => folder;
        public string GetTempFolder() => folder;
        public string GetDownloadFolder() => folder;
    }
}

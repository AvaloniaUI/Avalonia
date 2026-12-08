using System;
using Avalonia.Platform.Storage.FileIO;
using Avalonia.Utilities;
using Xunit;

namespace Avalonia.Base.UnitTests.Utilities;

public class UriExtensionsTests
{
    [Fact]
    public void Assembly_Name_From_Query_Parsed()
    {
        const string key = "assembly";
        const string value = "Avalonia.Themes.Simple";

        var uri = new Uri($"resm:Avalonia.Themes.Simple.Accents.BaseLight.xaml?{key}={value}");
        var name = uri.GetAssemblyNameFromQuery();

        Assert.Equal(value, name);
    }

    [Fact]
    public void Assembly_Name_From_Empty_Query_Not_Parsed()
    {
        var uri = new Uri("resm:Avalonia.Themes.Simple.Accents.BaseLight.xaml");
        var name = uri.GetAssemblyNameFromQuery();

        Assert.Equal(string.Empty, name);
    }
    
    [Theory]
    [InlineData("/home/Projects.txt")]
    [InlineData("/home/Stahování/Požární kniha 2.txt")]
    [InlineData("C:\\%51.txt")]
    [InlineData("/home/asd#xcv.txt")]
    [InlineData("C:\\\\Work\\Projects.txt")]
    public void Should_Convert_File_Path_To_Uri_And_Back(string path)
    {
        var uri = StorageProviderHelpers.UriFromFilePath(path, false);

        Assert.Equal(path, uri.LocalPath);
    }

    [Theory]
   
    [InlineData(@"\\?\D:\abcdefgh\abcdefgh\abcdefabcdefgh\abcdefghabcdefghabcdefgha\bcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefgh\abcdefghabcdefghabcdefgha\bcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefgh",
        @"D:\abcdefgh\abcdefgh\abcdefabcdefgh\abcdefghabcdefghabcdefgha\bcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefgh\abcdefghabcdefghabcdefgha\bcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefghabcdefgh")]
    public void Should_Convert_Long_File_Path_To_Uri_And_Back(string prepath,string path)
    {
        var uri = StorageProviderHelpers.UriFromFilePath(prepath, false);

        Assert.Equal(path, uri.LocalPath);
    }

    [Fact]
    public void Should_Keep_Server_Of_Long_Unc_Path()
    {
        var uri = StorageProviderHelpers.UriFromFilePath(@"\\?\UNC\server\share\file.txt", false);

        Assert.Equal("file://server/share/file.txt", uri.AbsoluteUri);
    }

    [Theory]
    [InlineData(@"C:\Work\Projects\", "file:///C:/Work/Projects/")]
    [InlineData(@"\\server\share\folder\", "file://server/share/folder/")]
    [InlineData(@"\\?\C:\Work\Projects\", "file:///C:/Work/Projects/")]
    [InlineData(@"\\?\UNC\server\share\folder\", "file://server/share/folder/")]
    [InlineData("/home/Projects/", "file:///home/Projects/")]
    [InlineData(@"/home/Projects\", "file:///home/Projects/")]
    public void Should_Not_Double_Trailing_Separator_Of_Directory_Path(string path, string expected)
    {
        var uri = StorageProviderHelpers.UriFromFilePath(path, true);

        Assert.Equal(expected, uri.AbsoluteUri);
    }
}

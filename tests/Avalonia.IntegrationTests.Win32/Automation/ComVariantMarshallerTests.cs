using System;
using System.Runtime.InteropServices;
using Xunit;
using AvaloniaComVariant = Avalonia.Win32.Automation.Marshalling.ComVariant;
using AvaloniaComVariantMarshaller = Avalonia.Win32.Automation.Marshalling.ComVariantMarshaller;
using RuntimeComVariant = System.Runtime.InteropServices.Marshalling.ComVariant;
using RuntimeComVariantMarshaller = System.Runtime.InteropServices.Marshalling.ComVariantMarshaller;

namespace Avalonia.IntegrationTests.Win32.Automation;

public class ComVariantMarshallerTests
{
    [Fact]
    public void ConvertToUnmanaged_Null_Returns_Empty_Variant()
    {
        var variant = AvaloniaComVariantMarshaller.ConvertToUnmanaged(null);

        Assert.Equal(VarEnum.VT_EMPTY, variant.VarType);
        Assert.Equal(RuntimeComVariantMarshaller.ConvertToUnmanaged(null).VarType, variant.VarType);
    }

    [Fact]
    public void ConvertToUnmanaged_DBNull_Returns_Null_Variant()
    {
        var variant = AvaloniaComVariantMarshaller.ConvertToUnmanaged(DBNull.Value);

        Assert.Equal(VarEnum.VT_NULL, variant.VarType);
        Assert.Equal(RuntimeComVariantMarshaller.ConvertToUnmanaged(DBNull.Value).VarType, variant.VarType);
    }

    [Fact]
    public void ConvertToManaged_Empty_Variant_Returns_Null()
    {
        Assert.Null(AvaloniaComVariantMarshaller.ConvertToManaged(default));
    }

    [Fact]
    public void ConvertToManaged_Null_Variant_Returns_DBNull()
    {
        var value = AvaloniaComVariantMarshaller.ConvertToManaged(AvaloniaComVariant.Null);

        Assert.Same(DBNull.Value, value);
        Assert.Same(RuntimeComVariantMarshaller.ConvertToManaged(RuntimeComVariant.Null), value);
    }
}

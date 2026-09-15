using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

//Jeans1 - size - M
//Jeans1 - color - white

[Table("Attributes")]
//length,width,height,weight... của sản phẩm lúc sử dụng(ko phải lúc đóng gói)
//entity này chỉ lưu specs như attr, ko lưu specs cho việc shipping/logistics
public class Attribute : Entity
{
    public string Name{set;get;} = null!;
    public string? Unit{set;get;}
    public AttributeDataType DataType{set;get;}
}
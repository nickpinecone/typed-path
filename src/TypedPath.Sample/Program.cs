using System;
using System.IO;

namespace TypedPath.Sample;

[TypedPath("Assets", originalFilename: true)]
public partial class Assets : ITypedPath
{
    public static string Wrap(string path)
    {
        return "Prefix/" + path;
    }
}

[TypedPath("Assets/SubFolder")]
public partial class SubFolder : ITypedPath
{
    public static string Wrap(string path)
    {
        return Path.GetFileName(path).Replace(".svg", ".png");
    }
}

// No ITypedPath and no Wrap: the generator emits plain string literals.
[TypedPath("Assets/SubFolder", originalFilename: true)]
public partial class RawSubFolder
{
}

public class Program
{
    public static void Main(string[] args)
    {
        Console.WriteLine(Assets.image);
        Console.WriteLine(Assets.SubFolder.NestedFolder.SuperNested);
        Console.WriteLine(Assets.SubFolder.logo);
        Console.WriteLine(Assets.DashedFolder.file);
        Console.WriteLine(Assets._1st);
        Console.WriteLine(SubFolder.Logo);
        Console.WriteLine(RawSubFolder.logo);
    }
}

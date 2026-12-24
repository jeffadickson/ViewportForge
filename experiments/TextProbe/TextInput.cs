namespace TextProbe;
/// <summary>Validates bounded UTF-16 before any native shaping call; failed changes preserve the accepted value.</summary>
public sealed class TextInput
{
    /// <summary>Most recently accepted label.</summary>
    public string Value { get; private set; }="";
    /// <summary>Accepts well-formed UTF-16 up to 1024 units; empty labels are valid.</summary>
    public bool TrySet(string? text)
    {
        if(text is null||text.Length>1024)return false;
        var remaining=text.AsSpan();
        while(!remaining.IsEmpty)
        {
            if(System.Text.Rune.DecodeFromUtf16(remaining,out _,out int consumed)!=System.Buffers.OperationStatus.Done)return false;
            remaining=remaining[consumed..];
        }
        Value=text;return true;
    }
    // Stryker disable all : This assertion harness is verification code; mutate the input validator above.
    /// <summary>Independent scalar decoding checks, runnable without initializing Avalonia.</summary>
    public static void AssertContract()
    {
        var input=new TextInput();if(!input.TrySet("valid"))throw new InvalidOperationException("valid rejected");
        foreach(var invalid in new string?[] { null,"\ud800","\udc00","a\ud800b",new('a',1025) })
            if(input.TrySet(invalid)||input.Value!="valid")throw new InvalidOperationException("Invalid input changed accepted state");
        if(!input.TrySet("\ud83d\ude00")||!input.TrySet("")||!input.TrySet(new('a',1024)))throw new InvalidOperationException("Valid boundary rejected");
        Console.WriteLine("input assertions passed: 5 invalid/atomic, 4 valid incl empty/pair/1024");
    }
    // Stryker restore all
}

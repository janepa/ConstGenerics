namespace ConstGenerics.Examples;

/// <summary>A type for each status code, so that a method can say which ones it accepts.</summary>
public class Response<T, int Status>(T body)
{
    public T Body => body;

    public int Code => Status;

    public bool IsError => Status >= 400;
}

public static class Handler
{
    public static string Handle(Response<string, 200> response) => response.Body;

    public static string Handle(Response<string, 404> response) => "Try another page";
}

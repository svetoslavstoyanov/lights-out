namespace LightsOut.Api.Common.OpenApi;

/// <summary>Describes a header of an answer. The action itself sets it.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ResponseHeaderAttribute(int status, string name, string description) : Attribute
{
    public int Status => status;

    public string Name => name;

    public string Description => description;
}

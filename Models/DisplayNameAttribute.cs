namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    public class DisplayNameAttribute : Attribute
    {
        public string Name { get; }

        public DisplayNameAttribute(string name)
        {
            Name = name;
        }
    }
}

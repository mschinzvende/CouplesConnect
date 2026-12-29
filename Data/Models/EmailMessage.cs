namespace CouplesConnect.Models
{
    public class EmailMessage
    {
        public string Subject { get; set; } = "";

        public string HtmlBody { get; set; } = "";

        public string? ReplyTo { get; set; }
    }
}

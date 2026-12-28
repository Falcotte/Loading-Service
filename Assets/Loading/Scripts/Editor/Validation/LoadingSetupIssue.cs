using UnityEditor;

namespace AngryKoala.Loading
{
    public sealed class LoadingSetupIssue
    {
        public string Code { get; }
        public string Field { get; }
        public string Message { get; }
        public MessageType Severity { get; }

        internal LoadingSetupIssue(string code, string field, string message, MessageType severity = MessageType.Error)
        {
            Code = code;
            Field = field;
            Message = message;
            Severity = severity;
        }
    }
}

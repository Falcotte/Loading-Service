namespace AngryKoala.Loading
{
    public readonly struct LoadingActivity
    {
        public string Operation { get; }
        public string SceneName { get; }
        public string StepName { get; }

        internal LoadingActivity(string operation, string sceneName, string stepName = null)
        {
            Operation = operation;
            SceneName = sceneName;
            StepName = stepName;
        }
    }
}

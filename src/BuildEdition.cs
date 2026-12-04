namespace EnduranceManager.SimHub
{
    // The DLL identity remains unchanged: install exactly one edition at a time.
    public static class BuildEdition
    {
#if EM_DEV
        public const bool Developer = true;
        public const string Name = "DEV";
#else
        public const bool Developer = false;
        public const string Name = "PUBLIC";
#endif
    }
}

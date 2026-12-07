// Corestrap.app main executable: a tiny universal (arm64 + x86_64) stub.
//
// The .NET app is published once per architecture (Contents/MacOS/Corestrap-arm64 and
// Corestrap-x86_64). This stub replaces itself with the one that matches the slice macOS chose
// to run, so "Open using Rosetta" in Finder gives the Intel build. execv keeps the process id,
// so Launch Services still delivers roblox-player:// links (Apple Events) to the .NET app.
#include <errno.h>
#include <limits.h>
#include <mach-o/dyld.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#if defined(__arm64__)
#define ENGINE "Corestrap-arm64"
#else
#define ENGINE "Corestrap-x86_64"
#endif

int main(int argc, char *argv[])
{
    (void)argc;

    char self[PATH_MAX];
    uint32_t size = sizeof(self);
    if (_NSGetExecutablePath(self, &size) != 0)
        return 1;

    char resolved[PATH_MAX];
    if (realpath(self, resolved) == NULL)
        strlcpy(resolved, self, sizeof(resolved));

    char *slash = strrchr(resolved, '/');
    if (slash == NULL)
        return 1;
    slash[1] = '\0';

    char engine[PATH_MAX];
    if (snprintf(engine, sizeof(engine), "%s%s", resolved, ENGINE) >= (int)sizeof(engine))
        return 1;

    argv[0] = engine;
    execv(engine, argv);

    fprintf(stderr, "Corestrap: could not start %s: %s\n", engine, strerror(errno));
    return 1;
}

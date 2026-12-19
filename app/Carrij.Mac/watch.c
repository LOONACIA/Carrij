// 앱만 가진 파이프 쓰기 끝이 닫히거나 서버가 먼저 끝나면 서버 그룹을 정리한다.
#include <errno.h>
#include <fcntl.h>
#include <poll.h>
#include <signal.h>
#include <spawn.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/wait.h>
#include <unistd.h>

extern char **environ;

static int start(pid_t *pid, char **args, int notify)
{
    posix_spawnattr_t attr;
    posix_spawn_file_actions_t files;
    int error = posix_spawnattr_init(&attr);
    if (error) return error;
    error = posix_spawn_file_actions_init(&files);
    if (!error) {
        error = posix_spawn_file_actions_addclose(&files, notify);
        if (!error) error = posix_spawn_file_actions_addopen(&files, STDIN_FILENO, "/dev/null", O_RDONLY, 0);
        if (!error) error = posix_spawnattr_setflags(&attr, POSIX_SPAWN_SETPGROUP);
        if (!error) error = posix_spawnattr_setpgroup(&attr, 0);
        if (!error) error = posix_spawn(pid, args[0], &files, &attr, args, environ);
        posix_spawn_file_actions_destroy(&files);
    }
    posix_spawnattr_destroy(&attr);
    return error;
}

static pid_t reap(pid_t pid, int *status, int options)
{
    pid_t result;
    do { result = waitpid(pid, status, options); } while (result < 0 && errno == EINTR);
    return result;
}

int main(int argc, char **argv)
{
    if (argc < 3) return 1;
    int notify = atoi(argv[1]);
    if (notify <= STDERR_FILENO) return 1;
    pid_t pid;
    int error = start(&pid, argv + 2, notify);
    // 서버 출력과 별개로 그룹 PID 또는 음수 errno를 한 번만 보낸다.
    signal(SIGPIPE, SIG_IGN);
    int result = error ? -error : pid;
    ssize_t n;
    do { n = write(notify, &result, sizeof result); } while (n < 0 && errno == EINTR);
    close(notify);
    if (error) return 1;

    struct pollfd parent = { STDIN_FILENO, POLLIN, 0 };
    int status = 0;
    int running = 1;
    while (n == sizeof result && (running = reap(pid, &status, WNOHANG) == 0)) {
        int ready = poll(&parent, 1, 100);
        if (ready > 0 || (ready < 0 && errno != EINTR)) break;
    }

    // 그룹 리더가 먼저 끝나도 손자가 SIGTERM을 무시할 수 있다.
    if (kill(-pid, SIGTERM) == 0) {
        for (int i = 0; ; i++) {
            if (running) running = reap(pid, &status, WNOHANG) == 0;
            if (kill(-pid, 0) < 0 && errno == ESRCH) break;
            if (i == 50) {
                kill(-pid, SIGKILL);
                break;
            }
            usleep(20000);
        }
    }
    if (running) reap(pid, &status, 0);
    return WIFEXITED(status) ? WEXITSTATUS(status) : 128 + WTERMSIG(status);
}

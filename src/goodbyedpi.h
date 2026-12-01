#define HOST_MAXLEN 253
#define MAX_PACKET_SIZE 65575

#ifndef DEBUG
#define debug(...) do {} while (0)
#else
#define debug(...) printf(__VA_ARGS__)
#endif

int main(int argc, char *argv[]);
void deinit_all(void);
void request_stop(void);
void service_report_running(void);

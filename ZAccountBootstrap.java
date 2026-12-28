import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.util.Arrays;

// Keep the bearer token out of process listings and sun.java.command.
public final class ZAccountBootstrap {
    public static void main(String[] args) throws Exception {
        String[] game = Arrays.copyOfRange(args, 1, args.length);
        String token = new BufferedReader(new InputStreamReader(System.in, "US-ASCII")).readLine();
        if (token == null || token.isEmpty()) throw new IllegalStateException("Missing session");
        int replaced = 0;
        for (int i = 1; i < game.length; i++) {
            if (("--accessToken".equals(game[i-1]) || "--session".equals(game[i-1]))
                    && "Z_AUTH_PIPE".equals(game[i])) {
                game[i] = token;
                replaced++;
            }
        }
        if (replaced != 1) throw new IllegalArgumentException("Invalid session arguments");
        Class.forName(args[0]).getMethod("main", String[].class).invoke(null, (Object)game);
    }
}

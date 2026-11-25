import {Config} from '@remotion/cli/config';

Config.setVideoImageFormat('png');
Config.setPixelFormat('yuv420p');
Config.setOverwriteOutput(true);
// The project path is long; through the node_modules junction the browser's path passed Windows' MAX_PATH. REMOTION_BROWSER
// points at the shared headless shell instead (optional).
if (process.env.REMOTION_BROWSER) Config.setBrowserExecutable(process.env.REMOTION_BROWSER);

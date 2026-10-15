import { JsExports } from "./jsExports";

export class TimerHelper {
    private static running = false;

    // Starts the requestAnimationFrame loop on this thread, unless it is already running.
    // The loop stops by itself once .NET reports that the render timer has no tick callback.
    public static requestAnimationFrames(): void {
        if (TimerHelper.running) {
            return;
        }

        TimerHelper.running = true;
        self.requestAnimationFrame(TimerHelper.onAnimationFrame);
    }

    private static onAnimationFrame(time: number): void {
        let keepRunning = false;
        try {
            const exports = JsExports.TimerHelper;
            // Exports are resolved asynchronously (especially in a worker), keep polling until they are available.
            keepRunning = exports ? exports.JsExportOnAnimationFrame(time) : true;
        } finally {
            if (keepRunning) {
                self.requestAnimationFrame(TimerHelper.onAnimationFrame);
            } else {
                TimerHelper.running = false;
            }
        }
    }
}

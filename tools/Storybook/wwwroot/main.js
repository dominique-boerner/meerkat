import { dotnet } from './_framework/dotnet.js'

// What stops the page from starting is said in place of the line that it is loading.
try {
    const runtime = await dotnet.create();
    // A link can name the story to begin with and the look: ?story=Buttons/PrimaryButton&look=light
    const asked = new URLSearchParams(location.search);
    await runtime.runMain(runtime.getConfig().mainAssemblyName, [asked.get("story") ?? "", asked.get("look") ?? ""]);
} catch (error) {
    document.getElementById('loading').textContent = 'The components could not be shown: ' + (error.message || error);
}

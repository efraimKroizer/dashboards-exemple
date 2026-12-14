import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

// Microsoft sign-in popup lands here (MSAL v5): hand the response back to the
// opener window instead of starting the whole app inside the popup.
const MSAL_REDIRECT_PATH = '/auth/redirect';

if (window.location.pathname === MSAL_REDIRECT_PATH) {
  import('@azure/msal-browser/redirect-bridge')
    .then(m => m.broadcastResponseToMainFrame())
    .catch(err => console.error(err));
} else {
  bootstrapApplication(App, appConfig)
    .catch((err) => console.error(err));
}

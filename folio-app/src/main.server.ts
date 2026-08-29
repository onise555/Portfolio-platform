import { bootstrapApplication, BootstrapContext } from '@angular/platform-browser';
import { App } from './app/app';
import { config } from './app/app.config.server';

/**
 * Angular 20 hands the server bootstrap a BootstrapContext and requires it to be passed on;
 * without it the platform is never assembled and every render fails with NG0401.
 */
const bootstrap = (context: BootstrapContext) => bootstrapApplication(App, config, context);

export default bootstrap;

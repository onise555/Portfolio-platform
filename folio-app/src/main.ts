import { provideAppInitializer } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

/**
 * A moment for the browser between the steps of starting up. Evaluating the code, building the
 * application and hydrating the page ran as one task, which held a throttled phone's main thread
 * for 400-550 ms: a tap in that time waited for all of it. With a yield after the code and another
 * after the providers, each step is a task of its own and a tap is answered between them.
 * `scheduler.yield()` where the browser has it - the rest of the start goes ahead of other queued
 * work - and a zero timeout where it does not. The browser's entry only; the server starts as before.
 */
const breath = (): Promise<void> => {
  const scheduler = (globalThis as { scheduler?: { yield?: () => Promise<void> } }).scheduler;
  return scheduler?.yield ? scheduler.yield() : new Promise(resolve => setTimeout(resolve, 0));
};

breath()
  .then(() => bootstrapApplication(App, { ...appConfig, providers: [...appConfig.providers, provideAppInitializer(breath)] }))
  .catch((err) => console.error(err));

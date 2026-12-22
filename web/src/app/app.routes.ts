import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: 'status',
    title: 'System status | SecurePolicyHub',
    loadComponent: () => import('./features/status/status-page').then((m) => m.StatusPage),
  },
  { path: '**', redirectTo: 'status' },
];

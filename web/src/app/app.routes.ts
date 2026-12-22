import { Routes } from '@angular/router';
import { roleGuard, signedInGuard, signedOutGuard } from './core/auth/auth.guards';

export const routes: Routes = [
  {
    path: 'login',
    title: 'Sign in | SecurePolicyHub',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./features/auth/login-page').then((m) => m.LoginPage),
  },
  {
    path: 'register',
    title: 'Create an account | SecurePolicyHub',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./features/auth/register-page').then((m) => m.RegisterPage),
  },
  {
    path: 'status',
    title: 'System status | SecurePolicyHub',
    loadComponent: () => import('./features/status/status-page').then((m) => m.StatusPage),
  },
  {
    path: '',
    canActivate: [signedInGuard],
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'Home | SecurePolicyHub',
        loadComponent: () => import('./features/home/home-page').then((m) => m.HomePage),
      },
      {
        path: 'security',
        title: 'Sign-in security | SecurePolicyHub',
        loadComponent: () => import('./features/account/security-page').then((m) => m.SecurityPage),
      },
      {
        path: 'policies',
        canActivate: [roleGuard('Customer', 'Agent')],
        children: [
          {
            path: '',
            title: 'Policies | SecurePolicyHub',
            loadComponent: () => import('./features/policies/policy-list-page').then((m) => m.PolicyListPage),
          },
          {
            path: 'new',
            title: 'New policy | SecurePolicyHub',
            canActivate: [roleGuard('Agent')],
            loadComponent: () => import('./features/policies/policy-form-page').then((m) => m.PolicyFormPage),
          },
          {
            path: ':id',
            title: 'Policy | SecurePolicyHub',
            loadComponent: () => import('./features/policies/policy-detail-page').then((m) => m.PolicyDetailPage),
          },
          {
            path: ':id/claim',
            title: 'File a claim | SecurePolicyHub',
            canActivate: [roleGuard('Customer')],
            loadComponent: () => import('./features/claims/claim-form-page').then((m) => m.ClaimFormPage),
          },
          {
            path: ':id/edit',
            title: 'Edit policy | SecurePolicyHub',
            canActivate: [roleGuard('Agent')],
            loadComponent: () => import('./features/policies/policy-form-page').then((m) => m.PolicyFormPage),
          },
        ],
      },
      {
        path: 'claims',
        canActivate: [roleGuard('Customer', 'Adjuster')],
        children: [
          {
            path: '',
            title: 'Claims | SecurePolicyHub',
            loadComponent: () => import('./features/claims/claim-list-page').then((m) => m.ClaimListPage),
          },
          {
            path: ':id',
            title: 'Claim | SecurePolicyHub',
            loadComponent: () => import('./features/claims/claim-detail-page').then((m) => m.ClaimDetailPage),
          },
        ],
      },
      {
        path: 'admin/audit',
        title: 'Audit log | SecurePolicyHub',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./features/admin/audit-page').then((m) => m.AuditPage),
      },
      {
        path: 'admin/claims-report',
        title: 'Claims report | SecurePolicyHub',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./features/admin/claims-report-page').then((m) => m.ClaimsReportPage),
      },
      {
        path: 'admin/customers',
        title: 'Customers | SecurePolicyHub',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./features/admin/customers-page').then((m) => m.CustomersPage),
      },
      {
        path: 'admin/users',
        title: 'Users | SecurePolicyHub',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./features/admin/users-page').then((m) => m.UsersPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];

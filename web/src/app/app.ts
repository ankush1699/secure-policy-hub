import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatToolbarModule } from '@angular/material/toolbar';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth/auth.service';

@Component({
  selector: 'app-root',
  imports: [MatButtonModule, MatToolbarModule, RouterLink, RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="skip" href="#content">Skip to content</a>
    <mat-toolbar>
      <a class="brand" routerLink="/">SecurePolicyHub</a>
      <span class="space"></span>
      @if (user()) {
        <button matButton type="button" (click)="signOut()">Sign out</button>
      } @else {
        <a matButton routerLink="/login">Sign in</a>
      }
    </mat-toolbar>
    <main id="content" tabindex="-1">
      <router-outlet />
    </main>
  `,
  styles: `
    .brand {
      color: inherit;
      font-weight: 600;
      text-decoration: none;
    }
    .space {
      flex: 1;
    }
    .skip {
      position: absolute;
      left: -9999px;
    }
    .skip:focus {
      left: 1rem;
      top: 1rem;
      z-index: 10;
      background: var(--mat-sys-surface);
      padding: 0.5rem 1rem;
    }
    main {
      display: block;
      max-width: 72rem;
      margin: 0 auto;
      padding: 2rem 1rem;
      outline: none;
    }
  `,
})
export class App {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly user = this.auth.user;

  protected signOut(): void {
    this.auth.logout().subscribe(() => void this.router.navigateByUrl('/login'));
  }
}

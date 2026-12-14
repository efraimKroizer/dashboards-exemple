import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../core/auth.service';

@Component({
  selector: 'app-forbidden',
  imports: [RouterLink],
  template: `
    <div class="page">
      <div class="screen state">
        <h2 style="margin:0">אין הרשאה למסך זה</h2>
        <p class="lede">המסך או הנתונים שביקשת אינם כלולים בהרשאות המשתמש שלך. לשינוי הרשאות פנו למנהל המשתמשים.</p>
        @if (home !== '/forbidden') { <p><a [routerLink]="home">למסך הראשי שלי ←</a></p> }
      </div>
    </div>
  `,
})
export class ForbiddenComponent {
  protected readonly home = inject(AuthService).homeUrl();
}

import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { DrugDto } from '../../core/models/drug.model';
import { DrugService } from '../../core/services/drug.service';
import { OrderService } from '../../core/services/order.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-medicine-detail',
  standalone: true,
  imports: [FormsModule, RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Medicine Details</h1>
        <p class="page-subtitle">Detailed specification and stock availability</p>
      </div>
      <a routerLink="/doctor/medicines" class="btn btn-secondary">← Back to Catalog</a>
    </div>

    @if (loading()) {
      <div class="card loading-state">Loading medicine details...</div>
    } @else if (errorMsg()) {
      <div class="alert alert-error">{{ errorMsg() }}</div>
    } @else if (drug(); as d) {
      <div class="card">
        <div class="detail-top">
          <div>
            <h2>{{ d.drugName }}</h2>
            <div class="detail-price">{{ d.price | currency:'INR' }}</div>
          </div>
          @if (d.isExpired) {
            <app-status-badge status="Expired" />
          } @else if (!d.isAvailable || d.quantity === 0) {
            <app-status-badge status="Unavailable" />
          } @else {
            <app-status-badge status="Available" />
          }
        </div>

        <p class="detail-desc">{{ d.description || 'No additional description available.' }}</p>

        <div class="detail-grid">
          <div class="detail-item">
            <span class="detail-label">Drug ID</span>
            <span>#{{ d.drugId }}</span>
          </div>
          <div class="detail-item">
            <span class="detail-label">Available Stock</span>
            <span>{{ d.quantity }} units</span>
          </div>
          <div class="detail-item">
            <span class="detail-label">Manufacturing Date</span>
            <span>{{ d.manufacturingDate | date:'mediumDate' }}</span>
          </div>
          <div class="detail-item">
            <span class="detail-label">Expiry Date</span>
            <span>{{ d.expiryDate | date:'mediumDate' }}</span>
          </div>
        </div>

        <div class="detail-actions">
          <input
            type="number"
            class="form-control"
            style="width: 100px;"
            min="1"
            [max]="d.quantity || 1"
            [(ngModel)]="quantity"
            [disabled]="!d.isAvailable || d.isExpired || d.quantity === 0"
          />
          <button
            type="button"
            class="btn btn-primary"
            [disabled]="!d.isAvailable || d.isExpired || d.quantity === 0 || adding()"
            (click)="addToCart(d)"
          >
            {{ adding() ? 'Adding...' : 'Add to Cart' }}
          </button>
          <a routerLink="/doctor/cart" class="btn btn-secondary">Go to Cart</a>
        </div>
      </div>
    }
  `,
  styles: [`
    .detail-top {
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      gap: 1rem;
      margin-bottom: 1rem;
    }
    .detail-price {
      font-size: 1.5rem;
      font-weight: 800;
      color: var(--primary);
      margin-top: 0.25rem;
    }
    .detail-desc {
      color: var(--slate-600);
      margin-bottom: 1.5rem;
    }
    .detail-grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
      gap: 1rem;
      padding: 1rem;
      background: var(--slate-100);
      border-radius: var(--radius-md);
      margin-bottom: 1.5rem;
    }
    .detail-item {
      display: flex;
      flex-direction: column;
      gap: 0.2rem;
    }
    .detail-label {
      font-size: 0.75rem;
      text-transform: uppercase;
      color: var(--slate-500);
      font-weight: 600;
    }
    .detail-actions {
      display: flex;
      align-items: center;
      gap: 0.75rem;
      flex-wrap: wrap;
    }
  `],
})
export class MedicineDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly drugService = inject(DrugService);
  private readonly orderService = inject(OrderService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly adding = signal(false);
  readonly errorMsg = signal<string | null>(null);
  readonly drug = signal<DrugDto | null>(null);
  quantity = 1;

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!id) {
      this.errorMsg.set('Invalid medicine ID.');
      this.loading.set(false);
      return;
    }

    this.drugService.getById(id).subscribe({
      next: (d) => {
        this.drug.set(d);
        this.loading.set(false);
      },
      error: (err) => {
        this.errorMsg.set(extractApiError(err, 'Medicine not found.'));
        this.loading.set(false);
      },
    });
  }

  addToCart(drug: DrugDto): void {
    this.adding.set(true);
    this.orderService.addToCart({ drugId: drug.drugId, quantity: Math.max(1, this.quantity) }).subscribe({
      next: () => {
        this.adding.set(false);
        this.toast.success(`Added ${this.quantity} × ${drug.drugName} to cart.`);
      },
      error: (err) => {
        this.adding.set(false);
        this.toast.error(extractApiError(err, 'Failed to add to cart.'));
      },
    });
  }
}

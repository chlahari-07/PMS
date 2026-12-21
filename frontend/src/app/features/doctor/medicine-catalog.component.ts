import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { DrugDto } from '../../core/models/drug.model';
import { DrugService } from '../../core/services/drug.service';
import { OrderService } from '../../core/services/order.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-medicine-catalog',
  standalone: true,
  imports: [FormsModule, RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Browse Medicines</h1>
        <p class="page-subtitle">Search the pharmacy catalog and add medicines to your cart</p>
      </div>
      <a routerLink="/doctor/cart" class="btn btn-secondary">
        Cart ({{ orderService.cartCount() }})
      </a>
    </div>

    <div class="card mb-2">
      <div class="toolbar" style="margin-bottom: 0;">
        <input
          type="text"
          class="form-control search-input"
          placeholder="Search medicine by name..."
          [(ngModel)]="searchTerm"
          (keyup.enter)="onSearch()"
        />
        <button type="button" class="btn btn-primary" (click)="onSearch()">Search</button>
        @if (searchTerm) {
          <button type="button" class="btn btn-secondary" (click)="resetSearch()">Reset</button>
        }
      </div>
    </div>

    @if (loading()) {
      <div class="card loading-state">Loading medicines...</div>
    } @else if (drugs().length === 0) {
      <div class="card empty-state">No medicines matched your search.</div>
    } @else {
      <div class="drug-grid">
        @for (drug of drugs(); track drug.drugId) {
          <div class="card drug-card">
            <div class="drug-card-top">
              <div>
                <h3 class="drug-name">{{ drug.drugName }}</h3>
                <div class="drug-price">{{ drug.price | currency:'INR' }}</div>
              </div>
              @if (drug.isExpired) {
                <app-status-badge status="Expired" />
              } @else if (!drug.isAvailable || drug.quantity === 0) {
                <app-status-badge status="Unavailable" />
              } @else if (drug.isLowStock) {
                <app-status-badge status="Low Stock" />
              } @else {
                <app-status-badge status="Available" />
              }
            </div>

            <p class="drug-desc">{{ drug.description || 'No description provided.' }}</p>

            <div class="drug-meta">
              <span>Stock: <strong>{{ drug.quantity }}</strong></span>
              <span>Expires: <strong>{{ drug.expiryDate | date:'mediumDate' }}</strong></span>
            </div>

            <div class="drug-actions">
              <div class="qty-wrap">
                <input
                  type="number"
                  class="form-control qty-input"
                  min="1"
                  [max]="drug.quantity || 1"
                  [ngModel]="getQty(drug.drugId)"
                  (ngModelChange)="setQty(drug.drugId, $event)"
                  [disabled]="!canOrder(drug)"
                />
                <button
                  type="button"
                  class="btn btn-primary btn-sm"
                  [disabled]="!canOrder(drug) || addingId() === drug.drugId"
                  (click)="addToCart(drug)"
                >
                  {{ addingId() === drug.drugId ? 'Adding...' : 'Add to Cart' }}
                </button>
              </div>
              <a [routerLink]="['/doctor/medicines', drug.drugId]" class="btn btn-secondary btn-sm">Details</a>
            </div>
          </div>
        }
      </div>
    }
  `,
  styles: [`
    .drug-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(290px, 1fr));
      gap: 1rem;
    }
    .drug-card {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
    }
    .drug-card-top {
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      gap: 0.5rem;
    }
    .drug-name {
      font-size: 1.05rem;
      font-weight: 700;
    }
    .drug-price {
      font-size: 1.1rem;
      font-weight: 800;
      color: var(--primary);
      margin-top: 0.15rem;
    }
    .drug-desc {
      margin: 0;
      color: var(--slate-600);
      font-size: 0.85rem;
      min-height: 2.4em;
    }
    .drug-meta {
      display: flex;
      justify-content: space-between;
      font-size: 0.8rem;
      color: var(--slate-500);
      padding-top: 0.5rem;
      border-top: 1px solid var(--slate-200);
    }
    .drug-actions {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 0.5rem;
      margin-top: auto;
    }
    .qty-wrap {
      display: flex;
      align-items: center;
      gap: 0.4rem;
    }
    .qty-input {
      width: 72px;
      padding: 0.35rem 0.5rem;
    }
  `],
})
export class MedicineCatalogComponent implements OnInit {
  private readonly drugService = inject(DrugService);
  readonly orderService = inject(OrderService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly drugs = signal<DrugDto[]>([]);
  readonly addingId = signal<number | null>(null);
  private readonly quantities = new Map<number, number>();

  searchTerm = '';

  ngOnInit(): void {
    this.loadAll();
  }

  loadAll(): void {
    this.loading.set(true);
    this.drugService.getAll().subscribe({
      next: (list) => {
        this.drugs.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load medicines.'));
      },
    });
  }

  onSearch(): void {
    if (!this.searchTerm.trim()) {
      this.loadAll();
      return;
    }
    this.loading.set(true);
    this.drugService.search(this.searchTerm).subscribe({
      next: (list) => {
        this.drugs.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Search failed.'));
      },
    });
  }

  resetSearch(): void {
    this.searchTerm = '';
    this.loadAll();
  }

  canOrder(drug: DrugDto): boolean {
    return drug.isAvailable && !drug.isExpired && drug.quantity > 0;
  }

  getQty(drugId: number): number {
    return this.quantities.get(drugId) ?? 1;
  }

  setQty(drugId: number, val: number): void {
    const qty = Math.max(1, Math.min(1000, Number(val) || 1));
    this.quantities.set(drugId, qty);
  }

  addToCart(drug: DrugDto): void {
    const quantity = this.getQty(drug.drugId);
    this.addingId.set(drug.drugId);
    this.orderService.addToCart({ drugId: drug.drugId, quantity }).subscribe({
      next: () => {
        this.addingId.set(null);
        this.toast.success(`Added ${quantity} × ${drug.drugName} to cart.`);
      },
      error: (err) => {
        this.addingId.set(null);
        this.toast.error(extractApiError(err, 'Could not add medicine to cart.'));
      },
    });
  }
}

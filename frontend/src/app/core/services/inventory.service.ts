import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { CreateInventoryStockDto, InventoryDto } from '../models/drug.model';

@Injectable({ providedIn: 'root' })
export class InventoryService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/inventory';

  getAll(): Observable<InventoryDto[]> {
    return this.http.get<InventoryDto[]>(this.baseUrl);
  }

  getById(id: number): Observable<InventoryDto> {
    return this.http.get<InventoryDto>(`${this.baseUrl}/${id}`);
  }

  addInward(dto: CreateInventoryStockDto): Observable<InventoryDto> {
    return this.http.post<InventoryDto>(`${this.baseUrl}/inward`, dto);
  }
}

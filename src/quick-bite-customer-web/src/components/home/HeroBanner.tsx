'use client';

import React, { useState } from 'react';
import { useRouter } from 'next/navigation';
import Link from 'next/link';
import { Search, Zap, ShieldCheck, ArrowRight, MapPin } from 'lucide-react';

export default function HeroBanner() {
  const router = useRouter();
  const [searchTerm, setSearchTerm] = useState('');

  const handleSearch = (e: React.FormEvent) => {
    e.preventDefault();
    if (!searchTerm.trim()) {
      router.push('/search');
      return;
    }
    router.push(`/search?q=${encodeURIComponent(searchTerm.trim())}`);
  };

  return (
    <section className="relative overflow-hidden bg-gradient-to-br from-orange-500 via-orange-600 to-red-600 text-white rounded-3xl sm:rounded-4xl shadow-2xl shadow-orange-500/20 my-4 sm:my-6">
      {/* Background Decorative Circles */}
      <div className="absolute -top-24 -right-24 w-96 h-96 bg-white/10 rounded-full blur-2xl pointer-events-none" />
      <div className="absolute -bottom-20 -left-20 w-80 h-80 bg-red-400/20 rounded-full blur-xl pointer-events-none" />

      <div className="relative max-w-5xl mx-auto px-6 sm:px-12 py-12 sm:py-16 flex flex-col items-center text-center">
        
        {/* Top Nearby Pill */}
        <div className="flex flex-wrap items-center justify-center gap-2 mb-6">
          <Link
            href="/nearby"
            className="inline-flex items-center gap-1.5 px-4 py-1.5 rounded-full bg-amber-400/95 hover:bg-amber-300 text-slate-900 text-xs sm:text-sm font-bold shadow-md transition-all hover:scale-105 active:scale-95"
          >
            <MapPin className="w-3.5 h-3.5 text-red-600" />
            <span>Tìm quán gần bạn</span>
          </Link>
        </div>

        {/* Main Slogan Heading */}
        <h1 className="text-3xl sm:text-5xl md:text-6xl font-black tracking-tight text-white leading-tight sm:leading-none drop-shadow-sm max-w-3xl">
          Đói bụng? <br className="sm:hidden" />
          <span className="text-transparent bg-clip-text bg-gradient-to-r from-amber-200 via-orange-100 to-white">
            QuickBite giao tận nơi
          </span>
        </h1>

        <p className="mt-4 sm:mt-5 text-sm sm:text-base md:text-lg text-orange-100/90 max-w-2xl font-medium leading-relaxed">
          Tìm nhanh món ăn yêu thích và các quán đang mở cửa quanh bạn.
        </p>

        {/* Big Interactive Search Form */}
        <form
          onSubmit={handleSearch}
          className="mt-8 w-full max-w-2xl bg-white p-2 rounded-2xl sm:rounded-full shadow-2xl shadow-black/20 flex flex-col sm:flex-row items-center gap-2 border border-white/40"
        >
          <div className="flex items-center gap-3 w-full pl-4 pr-2 py-1">
            <Search className="w-5 h-5 text-orange-500 shrink-0" />
            <input
              type="text"
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
              placeholder="Tìm tên món ăn hoặc nhà hàng..."
              className="w-full bg-transparent text-slate-800 text-sm sm:text-base placeholder-slate-400 outline-none font-medium"
            />
          </div>

          <button
            type="submit"
            className="w-full sm:w-auto px-6 py-3 bg-gradient-to-r from-orange-500 to-red-500 hover:from-orange-600 hover:to-red-600 text-white text-sm font-bold rounded-xl sm:rounded-full shadow-md shadow-orange-500/30 hover:shadow-orange-500/50 hover:scale-[1.02] active:scale-95 transition-all flex items-center justify-center gap-1.5 shrink-0 cursor-pointer"
          >
            <span>Tìm kiếm</span>
            <ArrowRight className="w-4 h-4" />
          </button>
        </form>

        {/* Key Highlight Badges */}
        <div className="mt-10 sm:mt-12 pt-6 border-t border-white/20 w-full max-w-2xl grid grid-cols-1 sm:grid-cols-2 gap-4 text-left">
          <div className="flex items-center gap-3 bg-white/10 backdrop-blur-md px-4 py-3 rounded-2xl border border-white/15">
            <div className="w-10 h-10 rounded-xl bg-orange-400/30 flex items-center justify-center shrink-0">
              <Zap className="w-5 h-5 text-amber-300" />
            </div>
            <div>
              <p className="text-sm font-bold text-white">Giao nhanh 20–30 phút</p>
              <p className="text-xs text-orange-100/90">Món ăn được chuẩn bị và giao nóng tận tay</p>
            </div>
          </div>

          <div className="flex items-center gap-3 bg-white/10 backdrop-blur-md px-4 py-3 rounded-2xl border border-white/15">
            <div className="w-10 h-10 rounded-xl bg-orange-400/30 flex items-center justify-center shrink-0">
              <ShieldCheck className="w-5 h-5 text-emerald-300" />
            </div>
            <div>
              <p className="text-sm font-bold text-white">Thực đơn minh bạch</p>
              <p className="text-xs text-orange-100/90">Giá bán và thông tin quán luôn rõ ràng</p>
            </div>
          </div>
        </div>

      </div>
    </section>
  );
}
